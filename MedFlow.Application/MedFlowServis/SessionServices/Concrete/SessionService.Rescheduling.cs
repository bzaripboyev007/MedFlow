using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.SessionServices.Concrete;

/// <summary>Kelmagan seanslar, kursni surish va seansni ko'chirish (sayt va Telegram).</summary>
public partial class SessionService
{
    public async Task<int> SweepMissedSessionsAsync(CancellationToken ct = default)
    {
        // Seans vaqtlari mahalliy "devor soati" sifatida saqlanadi - UtcNow bilan solishtirish 5 soat kechiktirardi.
        var threshold = ClinicClock.Now.AddMinutes(-SchedulingConstants.MissedSessionGraceMinutes);

        var overdueSessionIds = await _uow.Sessions.Query()
            .Where(s => s.Status == SessionStatus.Pending && s.ScheduledAt < threshold && s.Course.Status != CourseStatus.Paused)
            .OrderBy(s => s.ScheduledAt)
            .Select(s => s.Id)
            .ToListAsync(ct);

        var missedCount = 0;
        foreach (var id in overdueSessionIds)
        {
            // Shu kursning oldingi seansi 'Missed' bo'lganda qolganlari suriladi, shuning uchun
            // ro'yxat olingan paytdagi holatga ishonmay, seans hali ham muddati o'tganini qayta tekshiramiz.
            var stillOverdue = await _uow.Sessions.Query()
                .AnyAsync(s => s.Id == id && s.Status == SessionStatus.Pending && s.ScheduledAt < threshold && s.Course.Status != CourseStatus.Paused, ct);
            if (!stillOverdue)
            {
                continue;
            }

            await MarkMissedAsync(id, ct);
            missedCount++;
        }

        return missedCount;
    }

    private Task<bool> HasOpenSessionsAsync(long courseId, long exceptSessionId, CancellationToken ct)
    {
        return _uow.Sessions.Query()
            .AnyAsync(s => s.CourseId == courseId
                           && s.Id != exceptSessionId
                           && (s.Status == SessionStatus.Pending || s.Status == SessionStatus.Arrived || s.Status == SessionStatus.InProgress), ct);
    }

    /// <summary>
    /// Qolgan seanslarni hamshira bo'sh bo'lgan eng yaqin kunga suradi. <paramref name="requireFree"/> = true
    /// bo'lsa (bemor o'zi ko'chirganda) bo'sh kun topilmasa hech narsa o'zgarmaydi va false qaytadi.
    /// Aks holda (seans o'tkazib yuborilgan - uni qaytarib bo'lmaydi) 1 kunga suriladi va adminga
    /// "qo'lda qayta rejalashtiring" xabari ketadi.
    /// </summary>
    private async Task<bool> RescheduleRemainingAsync(long courseId, int fromSeqNo, CancellationToken ct, string? reason = null, bool requireFree = false)
    {
        List<Session> remaining = new();
        int? freeShift = null;
        var shiftDays = 0;

        // Bandlikni tekshirish va surish bitta jadval qulfi ostida: shu orada boshqa bron/kurs
        // aynan o'sha vaqtni egallab qo'ya olmaydi.
        var moved = await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireScheduleLockAsync(ct);

            remaining = await _uow.Sessions.Query()
                .Where(s => s.CourseId == courseId && s.SeqNo > fromSeqNo && s.Status == SessionStatus.Pending)
                .OrderBy(s => s.SeqNo)
                .ToListAsync(ct);
            if (remaining.Count == 0) return false;

            // Seanslar bloki bilan suriladi (tartib buzilmasin).
            freeShift = await FindFreeShiftDaysAsync(courseId, remaining, ct);
            if (freeShift is null && requireFree) return false;

            shiftDays = freeShift ?? SchedulingConstants.RescheduleShiftDays;
            foreach (var s in remaining)
            {
                s.ScheduledAt = s.ScheduledAt.AddDays(shiftDays);
                // Yangi vaqt uchun eslatma qaytadan yuborilsin
                s.ReminderSentAt = null;
                _uow.Sessions.Update(s);
            }

            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (!moved)
        {
            return remaining.Count == 0;
        }

        if (freeShift is null)
        {
            // Ilgari bu holat jim o'tib ketardi va hamshiraga bir vaqtda ikkita ish tushardi.
            await _notifications.NotifyAdminsAsync(
                $"⚠️ Kurs #{courseId}: {MaxRescheduleShiftDays} kun ichida hamshira bo'sh vaqti topilmadi. " +
                $"Qolgan {remaining.Count} ta seans {shiftDays} kunga surildi, lekin boshqa ish bilan ustma-ust tushishi mumkin - " +
                "qo'lda qayta rejalashtiring.", ct);
        }

        var course = await _uow.Courses.GetByIdAsync(courseId, ct);
        if (course is not null)
        {
            var next = remaining[0].ScheduledAt;
            var text = $"{reason ?? "⚠️ Bitta seans o'tkazib yuborildi."} Qolgan {remaining.Count} ta seans {shiftDays} kunga surildi.\n" +
                       $"Keyingi seans: {next:dd.MM.yyyy HH:mm}";
            await _notifications.NotifyPatientAsync(course.PatientId, text, ct);
            foreach (var nurseId in remaining.Select(s => s.NurseId).Distinct())
            {
                await _notifications.NotifyNurseAsync(nurseId, $"📅 Kurs #{courseId}: {text}", ct);
            }
        }

        return true;
    }

    /// <summary>
    /// Qolgan seanslarni bir xil kunga surganda har bir hamshira barcha yangi vaqtlarda bo'sh bo'ladigan
    /// eng kichik siljish (kun). Shu kursning o'z seanslari bandlik deb hisoblanmaydi. Topilmasa - null.
    /// </summary>
    private async Task<int?> FindFreeShiftDaysAsync(long courseId, List<Session> remaining, CancellationToken ct)
    {
        var byNurse = remaining.GroupBy(s => s.NurseId).ToList();
        // Uyga tashrif kursi bo'lsa - yo'l vaqti ham hisobga olinadi (1.9)
        var isHome = await _uow.Courses.Query()
            .Where(c => c.Id == courseId)
            .Select(c => c.LocationType == LocationType.Home)
            .FirstOrDefaultAsync(ct);

        for (var days = SchedulingConstants.RescheduleShiftDays; days <= MaxRescheduleShiftDays; days++)
        {
            var allFree = true;
            foreach (var group in byNurse)
            {
                var shifted = group.Select(s => s.ScheduledAt.AddDays(days)).ToList();
                if (!await _availability.IsAvailableForAllAsync(group.Key, shifted, ct, excludeCourseId: courseId, newIsHome: isHome))
                {
                    allFree = false;
                    break;
                }
            }

            if (allFree)
            {
                return days;
            }
        }

        return null;
    }

    public async Task<SessionDto?> PostponeAsync(long sessionId, bool byStaff = false, CancellationToken ct = default)
    {
        var session = await LoadSessionAsync(sessionId, ct);
        if (session is null)
        {
            AddError($"{nameof(Session)} (Id={sessionId}) topilmadi.");
            return null;
        }

        if (session.Status != SessionStatus.Pending)
        {
            AddError("Faqat hali boshlanmagan seansni ko'chirish mumkin.");
            return null;
        }

        if (session.Course.Status is CourseStatus.Cancelled or CourseStatus.Done)
        {
            AddError("Kurs yakunlangan yoki bekor qilingan.");
            return null;
        }

        if (session.ScheduledAt - ClinicClock.Now < TimeSpan.FromMinutes(SchedulingConstants.MinPatientChangeNoticeMinutes))
        {
            AddError($"Seansni kamida {SchedulingConstants.MinPatientChangeNoticeMinutes} daqiqa oldin ko'chirish mumkin. Klinikaga qo'ng'iroq qiling.");
            return null;
        }

        // Cheksiz ko'chirish kursni hech qachon tugamaydigan qilib qo'yardi.
        if (!byStaff && session.Course.PostponeCount >= SchedulingConstants.MaxPatientPostponesPerCourse)
        {
            AddError($"Bu kurs seanslarini o'zingiz {SchedulingConstants.MaxPatientPostponesPerCourse} marta ko'chirgansiz. " +
                     "Yana ko'chirish uchun klinikaga qo'ng'iroq qiling.");
            return null;
        }

        // Shu seans va undan keyingilari bir blok bo'lib hamshira bo'sh bo'lgan eng yaqin kunga suriladi;
        // bemor va hamshiraga xabar RescheduleRemainingAsync ichida yuboriladi. Bo'sh kun topilmasa -
        // hech narsa o'zgarmaydi (hamshiraga ikki ish bir vaqtga tushmasin).
        var oldAt = session.ScheduledAt;
        var moved = await RescheduleRemainingAsync(session.CourseId, session.SeqNo - 1, ct,
            reason: $"🔁 {oldAt:dd.MM HH:mm} dagi seans bemor iltimosi bilan ko'chirildi.", requireFree: true);
        if (!moved)
        {
            AddError($"Yaqin {MaxRescheduleShiftDays} kun ichida hamshiraning bo'sh vaqti topilmadi. Klinikaga qo'ng'iroq qiling.");
            return null;
        }

        var course = byStaff ? null : await _uow.Courses.GetByIdAsync(session.CourseId, ct);
        if (course is not null)
        {
            course.PostponeCount++;
            _uow.Courses.Update(course);
            await _uow.SaveChangesAsync(ct);
        }

        session = (await LoadSessionAsync(sessionId, ct))!;
        return EntityProjection<Session, SessionDto>.Map(session);
    }

    public async Task<string> PostponeFromTelegramAsync(long sessionId, long chatId, CancellationToken ct = default)
    {
        var chatPhone = await _uow.TelegramLinks.Query()
            .Where(l => l.ChatId == chatId)
            .Select(l => l.PhoneNumber)
            .FirstOrDefaultAsync(ct);

        var owner = await _uow.Sessions.Query()
            .Where(s => s.Id == sessionId)
            .Select(s => new { s.Course.Patient.Phone, ParentPhone = s.Course.Patient.Parent != null ? s.Course.Patient.Parent.Phone : null })
            .FirstOrDefaultAsync(ct);

        if (owner is null || chatPhone is null
            || !(PhoneNumberNormalizer.SameNumber(chatPhone, owner.Phone) || PhoneNumberNormalizer.SameNumber(chatPhone, owner.ParentPhone)))
        {
            return "Seans topilmadi.";
        }

        var result = await PostponeAsync(sessionId, byStaff: false, ct);
        if (result is null || !IsValid)
        {
            return "❌ " + (Errors.Select(e => e.ErrorResult.ErrorMessage).FirstOrDefault() ?? "Ko'chirib bo'lmadi.");
        }

        return $"✅ Seans ko'chirildi. Yangi vaqt: {result.ScheduledAt:dd.MM.yyyy HH:mm}";
    }
}

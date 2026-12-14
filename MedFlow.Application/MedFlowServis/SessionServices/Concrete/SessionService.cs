using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.SessionServices.Concrete;

public class SessionService : StatusGenericHandler, ISessionService
{
    /// <summary>Qolgan seanslar bo'sh vaqtga to'g'ri kelguncha eng ko'pi bilan shuncha kunga suriladi.</summary>
    private const int MaxRescheduleShiftDays = 14;

    private readonly IUnitOfWork _uow;
    private readonly INotificationSender _notifications;
    private readonly INurseAvailabilityService _availability;

    public SessionService(IUnitOfWork uow, INotificationSender notifications, INurseAvailabilityService availability)
    {
        _uow = uow;
        _notifications = notifications;
        _availability = availability;
    }

    public async Task<SessionDto?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var session = await LoadSessionAsync(id, ct);
        if (session is null)
        {
            AddError($"{nameof(Session)} (Id={id}) topilmadi.");
            return null;
        }

        return EntityProjection<Session, SessionDto>.Map(session);
    }

    public async Task<List<SessionDto>> ListByCourseAsync(long courseId, CancellationToken ct = default)
    {
        return await _uow.Sessions.Query()
            .Where(s => s.CourseId == courseId)
            .OrderBy(s => s.SeqNo)
            .ProjectTo<SessionDto>()
            .ToListAsync(ct);
    }

    public async Task<SessionDto?> ArriveAsync(long sessionId, CancellationToken ct = default)
    {
        var session = await LoadSessionAsync(sessionId, ct);
        if (session is null)
        {
            AddError($"{nameof(Session)} (Id={sessionId}) topilmadi.");
            return null;
        }

        if (session.Status != SessionStatus.Pending)
        {
            AddError($"Seans '{session.Status}' holatida - 'Keldim' faqat 'Pending' holatda mumkin.");
            return null;
        }

        session.Status = SessionStatus.Arrived;
        // ScheduledAt bilan bir xil "devor soati"da - kechikishni to'g'ri hisoblash uchun
        session.ActualStartAt = ClinicClock.Now;
        _uow.Sessions.Update(session);

        var course = await _uow.Courses.GetByIdAsync(session.CourseId, ct);
        if (course is { Status: CourseStatus.Pending })
        {
            course.Status = CourseStatus.Active;
            _uow.Courses.Update(course);
        }

        await _uow.SaveChangesAsync(ct);
        return EntityProjection<Session, SessionDto>.Map(session);
    }

    public async Task<SessionDto?> CompleteAsync(long sessionId, string? notes, CancellationToken ct = default)
    {
        var session = await LoadSessionAsync(sessionId, ct);
        if (session is null)
        {
            AddError($"{nameof(Session)} (Id={sessionId}) topilmadi.");
            return null;
        }

        if (session.Status != SessionStatus.Arrived && session.Status != SessionStatus.InProgress)
        {
            AddError($"Seans '{session.Status}' holatida - avval 'Keldim' bosilishi kerak.");
            return null;
        }

        session.Status = SessionStatus.Done;
        session.ActualEndAt = ClinicClock.Now;
        session.Notes = notes;
        _uow.Sessions.Update(session);

        var course = await _uow.Courses.GetByIdAsync(session.CourseId, ct);
        if (course is null)
        {
            AddError($"{nameof(TreatmentCourse)} (Id={session.CourseId}) topilmadi.");
            return null;
        }

        course.CompletedSessions += 1;

        // Kurs ochiq seans qolmaganda yakunlanadi. Faqat "CompletedSessions >= TotalSessions"
        // sharti bilan bitta seans 'Missed' bo'lgan kurs hech qachon 'Done' bo'lmas edi
        // (va unga to'lov yaratib bo'lmasdi).
        if (!await HasOpenSessionsAsync(course.Id, session.Id, ct))
        {
            course.Status = CourseStatus.Done;
        }

        _uow.Courses.Update(course);
        await _uow.SaveChangesAsync(ct);

        return EntityProjection<Session, SessionDto>.Map(session);
    }

    public async Task<SessionDto?> MarkMissedAsync(long sessionId, CancellationToken ct = default)
    {
        var session = await LoadSessionAsync(sessionId, ct);
        if (session is null)
        {
            AddError($"{nameof(Session)} (Id={sessionId}) topilmadi.");
            return null;
        }

        if (session.Status != SessionStatus.Pending)
        {
            AddError($"Seans '{session.Status}' holatida - 'Missed' faqat 'Pending' holatdan mumkin.");
            return null;
        }

        session.Status = SessionStatus.Missed;
        _uow.Sessions.Update(session);

        // Oxirgi ochiq seans o'tkazib yuborilgan bo'lsa, kurs "osilib" qolmasligi uchun yopiladi.
        if (!await HasOpenSessionsAsync(session.CourseId, session.Id, ct))
        {
            var course = await _uow.Courses.GetByIdAsync(session.CourseId, ct);
            if (course is { Status: CourseStatus.Pending or CourseStatus.Active })
            {
                course.Status = CourseStatus.Done;
                _uow.Courses.Update(course);
            }
        }

        await _uow.SaveChangesAsync(ct);

        await RescheduleRemainingAsync(session.CourseId, session.SeqNo, ct);

        return EntityProjection<Session, SessionDto>.Map(session);
    }

    public async Task<List<MedicineIssueDto>> IssueMedicineAsync(long sessionId, int medicineId, int quantity, CancellationToken ct = default)
    {
        if (quantity <= 0)
        {
            AddError("Miqdor 0 dan katta bo'lishi kerak.");
            return new List<MedicineIssueDto>();
        }

        var session = await LoadSessionAsync(sessionId, ct);
        if (session is null)
        {
            AddError($"{nameof(Session)} (Id={sessionId}) topilmadi.");
            return new List<MedicineIssueDto>();
        }

        var medicine = await _uow.Medicines.GetByIdAsync(medicineId, ct);
        if (medicine is null)
        {
            AddError($"{nameof(Medicine)} (Id={medicineId}) topilmadi.");
            return new List<MedicineIssueDto>();
        }

        // Dori faqat hamshira bemor oldida bo'lgan (yoki o'sha seans yakunlangan) paytda yoziladi.
        if (session.Status is not (SessionStatus.Arrived or SessionStatus.InProgress or SessionStatus.Done))
        {
            AddError($"Seans '{session.Status}' holatida - dori faqat 'Keldim' bosilgan yoki yakunlangan seansga yoziladi.");
            return new List<MedicineIssueDto>();
        }

        var patientId = session.Course.PatientId;

        var walletEntries = await _uow.WalletEntries.Query()
            .Where(w => w.PatientId == patientId && w.MedicineId == medicineId && w.RemainingQty > 0)
            .OrderBy(w => w.PurchasedAt)
            .ToListAsync(ct);

        // Avval yetarliligini tekshiramiz, keyin o'zgartiramiz: aks holda shkaf qoldig'i kamaytirilib,
        // ombor yetmay qolganda xatolik qaytarilardi.
        var fromPharmacy = Math.Max(0, quantity - walletEntries.Sum(w => w.RemainingQty));
        if (fromPharmacy > medicine.StockQty)
        {
            AddError("Bemor shkafida yetarli dori yo'q va omborda ham yetarli qoldiq yo'q.");
            return new List<MedicineIssueDto>();
        }

        var remaining = quantity;
        var paidFromWallet = 0;   // dorixonadan shkafga olingan - xaridda to'lov yozilmagan, shu yerda hisoblanadi
        var freeFromWallet = 0;   // bemor o'zi olib kelgan (External) - narxi 0
        foreach (var entry in walletEntries)
        {
            if (remaining <= 0) break;
            var take = Math.Min(entry.RemainingQty, remaining);
            entry.RemainingQty -= take;
            remaining -= take;
            if (entry.Source == WalletSource.Pharmacy) paidFromWallet += take; else freeFromWallet += take;
            _uow.WalletEntries.Update(entry);
        }

        var results = new List<MedicineIssue>();

        if (paidFromWallet > 0)
        {
            results.Add(await AddWalletIssueAsync(session, patientId, medicine, paidFromWallet, medicine.Price * paidFromWallet, ct));
        }

        if (freeFromWallet > 0)
        {
            results.Add(await AddWalletIssueAsync(session, patientId, medicine, freeFromWallet, 0m, ct));
        }

        if (remaining > 0)
        {
            medicine.StockQty -= remaining;
            _uow.Medicines.Update(medicine);

            var pharmacyIssue = new MedicineIssue
            {
                MedicineId = medicineId,
                PatientId = patientId,
                NurseId = session.NurseId,
                SessionId = session.Id,
                Quantity = remaining,
                Source = IssueSource.Pharmacy,
                PriceAtIssue = medicine.Price * remaining,
                IssuedAt = DateTimeOffset.UtcNow
            };
            await _uow.MedicineIssues.AddAsync(pharmacyIssue, ct);
            results.Add(pharmacyIssue);
        }

        await _uow.SaveChangesAsync(ct);

        var dtos = results.Select(EntityProjection<MedicineIssue, MedicineIssueDto>.Map).ToList();
        dtos.ForEach(d => d.MedicineName = medicine.Name);
        return dtos;
    }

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

    private async Task<MedicineIssue> AddWalletIssueAsync(
        Session session, long patientId, Medicine medicine, int quantity, decimal price, CancellationToken ct)
    {
        var issue = new MedicineIssue
        {
            MedicineId = medicine.Id,
            PatientId = patientId,
            NurseId = session.NurseId,
            SessionId = session.Id,
            Quantity = quantity,
            Source = IssueSource.PatientWallet,
            PriceAtIssue = price,
            IssuedAt = DateTimeOffset.UtcNow
        };
        await _uow.MedicineIssues.AddAsync(issue, ct);
        return issue;
    }

    private Task<bool> HasOpenSessionsAsync(long courseId, long exceptSessionId, CancellationToken ct)
    {
        return _uow.Sessions.Query()
            .AnyAsync(s => s.CourseId == courseId
                           && s.Id != exceptSessionId
                           && (s.Status == SessionStatus.Pending || s.Status == SessionStatus.Arrived || s.Status == SessionStatus.InProgress), ct);
    }

    private async Task RescheduleRemainingAsync(long courseId, int fromSeqNo, CancellationToken ct)
    {
        var remaining = await _uow.Sessions.Query()
            .Where(s => s.CourseId == courseId && s.SeqNo > fromSeqNo && s.Status == SessionStatus.Pending)
            .OrderBy(s => s.SeqNo)
            .ToListAsync(ct);

        if (remaining.Count == 0) return;

        // Seanslar bloki bilan suriladi (tartib buzilmasin). Ilgari doim 1 kunga surilardi va hamshira
        // o'sha vaqtda boshqa seans/bronda band bo'lsa, unga bir vaqtda ikkita ish tushib qolardi.
        var shiftDays = await FindFreeShiftDaysAsync(courseId, remaining, ct) ?? SchedulingConstants.RescheduleShiftDays;

        foreach (var s in remaining)
        {
            s.ScheduledAt = s.ScheduledAt.AddDays(shiftDays);
            // Yangi vaqt uchun eslatma qaytadan yuborilsin
            s.ReminderSentAt = null;
            _uow.Sessions.Update(s);
        }

        await _uow.SaveChangesAsync(ct);

        var course = await _uow.Courses.GetByIdAsync(courseId, ct);
        if (course is not null)
        {
            var next = remaining[0].ScheduledAt;
            var text = $"⚠️ Bitta seans o'tkazib yuborildi. Qolgan {remaining.Count} ta seans {shiftDays} kunga surildi.\n" +
                       $"Keyingi seans: {next:dd.MM.yyyy HH:mm}";
            await _notifications.NotifyPatientAsync(course.PatientId, text, ct);
            foreach (var nurseId in remaining.Select(s => s.NurseId).Distinct())
            {
                await _notifications.NotifyNurseAsync(nurseId, $"📅 Kurs #{courseId}: {text}", ct);
            }
        }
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

    private async Task<Session?> LoadSessionAsync(long id, CancellationToken ct)
    {
        return await _uow.Sessions.Query()
            .Include(s => s.Nurse)
            .Include(s => s.Course)
            .FirstOrDefaultAsync(s => s.Id == id, ct);
    }

    public async Task<List<NurseDayItemDto>> GetNurseDayAsync(int nurseId, DateOnly day, CancellationToken ct = default)
    {
        var from = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = from.AddDays(1);

        var sessions = await _uow.Sessions.Query()
            .Where(s => s.NurseId == nurseId && s.ScheduledAt >= from && s.ScheduledAt < to
                        && s.Status != SessionStatus.Cancelled)
            .Select(s => new
            {
                s.Id,
                s.CourseId,
                s.ScheduledAt,
                s.SeqNo,
                s.Course.TotalSessions,
                s.Status,
                PatientName = s.Course.Patient.FullName,
                Phone = s.Course.Patient.Phone ?? (s.Course.Patient.Parent != null ? s.Course.Patient.Parent.Phone : null),
                s.Course.Patient.Allergies,
                IsHome = s.Course.LocationType == LocationType.Home,
                s.Course.Address
            })
            .ToListAsync(ct);

        var dayText = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var bookings = await _uow.Bookings.Query()
            .Where(b => b.NurseId == nurseId && !b.IsDeleted && b.BookingDate == dayText
                        && b.StatusId != StatusIdConst.CANCELED)
            .Select(b => new
            {
                b.Id,
                b.BookingTime,
                Status = b.Status != null ? b.Status.NameUz : "",
                b.FullName,
                b.Phone,
                IsHome = b.ServiceType == BookingConstants.ServiceTypeHome,
                b.Address,
                b.Landmark
            })
            .ToListAsync(ct);

        var items = sessions
            .Select(s => new NurseDayItemDto
            {
                Kind = "session",
                Id = s.Id,
                CourseId = s.CourseId,
                Time = s.ScheduledAt.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                Progress = $"{s.SeqNo}/{s.TotalSessions}",
                Status = s.Status.ToString(),
                PatientName = s.PatientName,
                PatientPhone = s.Phone,
                Allergies = s.Allergies,
                IsHome = s.IsHome,
                Address = s.IsHome ? s.Address : null
            })
            .Concat(bookings.Select(b => new NurseDayItemDto
            {
                Kind = "booking",
                Id = b.Id,
                Time = b.BookingTime,
                Status = b.Status,
                PatientName = b.FullName,
                PatientPhone = b.Phone,
                IsHome = b.IsHome,
                Address = b.Address,
                Landmark = b.Landmark
            }))
            .OrderBy(i => i.Time, StringComparer.Ordinal)
            .ToList();

        foreach (var item in items.Where(i => i.IsHome && !string.IsNullOrWhiteSpace(i.Address)))
        {
            item.MapUrl = $"https://yandex.uz/maps/?text={Uri.EscapeDataString(item.Address!)}";
        }

        return items;
    }
}

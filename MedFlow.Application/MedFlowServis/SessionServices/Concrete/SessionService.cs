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

public class SessionService : StatusGenericHandler, ISessionService
{
    /// <summary>Qolgan seanslar bo'sh vaqtga to'g'ri kelguncha eng ko'pi bilan shuncha kunga suriladi.</summary>
    private const int MaxRescheduleShiftDays = 14;

    private readonly IUnitOfWork _uow;
    private readonly INotificationSender _notifications;
    private readonly INurseAvailabilityService _availability;

    private readonly IMedicineStockService _stock;

    public SessionService(IUnitOfWork uow, INotificationSender notifications, INurseAvailabilityService availability, IMedicineStockService stock)
    {
        _uow = uow;
        _stock = stock;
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
        var courseFinished = false;
        if (!await HasOpenSessionsAsync(course.Id, session.Id, ct))
        {
            course.Status = CourseStatus.Done;
            courseFinished = true;
        }

        _uow.Courses.Update(course);
        await _uow.SaveChangesAsync(ct);

        if (courseFinished)
        {
            // Kurs tugadi - bemordan hamshira bahosini so'raymiz (Telegram ⭐1..⭐5)
            await _notifications.NotifyPatientAsync(course.PatientId,
                $"✅ Davolash kursi #{course.Id} yakunlandi. Hamshira xizmatini baholang:",
                MedFlow.Application.MedFlowServis.FeedbackServices.FeedbackButtons.For(
                    MedFlow.Application.MedFlowServis.FeedbackServices.FeedbackButtons.CourseKind, course.Id), ct);
        }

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

        // Hali vaqti kelmagan seansni "o'tkazib yuborilgan" deb bo'lmaydi: bu qolgan seanslarni surib,
        // bemorga xabar yuborib yuborardi. Kelajakdagi seans uchun - ko'chirish yoki kursni to'xtatish.
        if (session.ScheduledAt > ClinicClock.Now)
        {
            AddError($"Seans vaqti ({session.ScheduledAt:dd.MM.yyyy HH:mm}) hali kelmagan - uni 'o'tkazib yuborilgan' deb belgilab bo'lmaydi.");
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

    public async Task<List<MedicineIssueDto>> IssueMedicineAsync(long sessionId, int medicineId, int quantity, bool allergyAcknowledged = false, CancellationToken ct = default)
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

        // Kurs yopilgan yoki to'lovi yozilgan bo'lsa, yangi dori hech qachon hisobga tushmay qolardi.
        if (session.Course.Status is CourseStatus.Done or CourseStatus.Cancelled
            || await _uow.Payments.Query().AnyAsync(p => p.CourseId == session.CourseId, ct))
        {
            AddError("Kurs yopilgan yoki uning to'lovi allaqachon yozilgan - endi dori biriktirib bo'lmaydi.");
            return new List<MedicineIssueDto>();
        }

        var patientId = session.Course.PatientId;

        // Allergiya: ogohlantirish + tasdiq (avtomatik taqiq emas - matnli moslik 100% ishonchli emas)
        if (!allergyAcknowledged)
        {
            var allergies = await _uow.Patients.Query()
                .Where(p => p.Id == patientId)
                .Select(p => p.Allergies)
                .FirstOrDefaultAsync(ct);
            if (AllergyMatcher.FindConflict(allergies, medicine.Name, medicine.ActiveIngredient) is not null)
            {
                AddError($"{AllergyMatcher.ErrorPrefix} bemor kartasida \"{allergies!.Trim()}\" qayd etilgan - \"{medicine.Name}\" mos kelishi mumkin. " +
                         "Shifokor ko'rsatmasini tekshiring.");
                return new List<MedicineIssueDto>();
            }
        }

        var walletEntries = await _uow.WalletEntries.Query()
            .Where(w => w.PatientId == patientId && w.MedicineId == medicineId && w.RemainingQty > 0)
            .OrderBy(w => w.PurchasedAt)
            .ToListAsync(ct);

        // Avval yetarliligini tekshiramiz, keyin o'zgartiramiz: aks holda shkaf qoldig'i kamaytirilib,
        // ombor yetmay qolganda xatolik qaytarilardi.
        var fromPharmacy = Math.Max(0, quantity - walletEntries.Sum(w => w.RemainingQty));
        // Ombordan faqat muddati o'tmagan partiyalar hisoblanadi (FEFO)
        if (fromPharmacy > 0 && fromPharmacy > await _stock.GetUsableQtyAsync(medicineId, ct))
        {
            AddError("Bemor shkafida yetarli dori yo'q va omborda ham muddati o'tmagan yetarli qoldiq yo'q.");
            return new List<MedicineIssueDto>();
        }

        var remaining = quantity;
        var paidFromWallet = 0;   // dorixonadan shkafga olingan - xaridda to'lov yozilmagan, shu yerda hisoblanadi
        var paidFromWalletAmount = 0m;
        var freeFromWallet = 0;   // bemor o'zi olib kelgan (External) - narxi 0
        foreach (var entry in walletEntries)
        {
            if (remaining <= 0) break;
            var take = Math.Min(entry.RemainingQty, remaining);
            entry.RemainingQty -= take;
            remaining -= take;
            if (entry.Source == WalletSource.Pharmacy)
            {
                paidFromWallet += take;
                // Xarid paytidagi narx (eski yozuvlarda bo'lmasa - joriy narx): oraliqda narx o'zgarsa hisob buzilmasin.
                paidFromWalletAmount += (entry.UnitPrice ?? medicine.Price) * take;
            }
            else
            {
                freeFromWallet += take;
            }

            _uow.WalletEntries.Update(entry);
        }

        var results = new List<MedicineIssue>();

        if (paidFromWallet > 0)
        {
            results.Add(await AddWalletIssueAsync(session, patientId, medicine, paidFromWallet, paidFromWalletAmount, ct));
        }

        if (freeFromWallet > 0)
        {
            results.Add(await AddWalletIssueAsync(session, patientId, medicine, freeFromWallet, 0m, ct));
        }

        if (remaining > 0)
        {
            // FEFO: eng yaqin muddatli partiyadan; har partiya - alohida berish yozuvi
            var takes = await _stock.TakeAsync(medicine, remaining, ct);
            if (takes is null)
            {
                AddError("Omborda muddati o'tmagan yetarli dori yo'q.");
                return new List<MedicineIssueDto>();
            }

            foreach (var take in takes)
            {
                var pharmacyIssue = new MedicineIssue
                {
                    MedicineId = medicineId,
                    BatchId = take.BatchId,
                    PatientId = patientId,
                    NurseId = session.NurseId,
                    SessionId = session.Id,
                    Quantity = take.Quantity,
                    Source = IssueSource.Pharmacy,
                    PriceAtIssue = medicine.Price * take.Quantity,
                    IssuedAt = DateTimeOffset.UtcNow
                };
                await _uow.MedicineIssues.AddAsync(pharmacyIssue, ct);
                results.Add(pharmacyIssue);
            }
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

        // Bronlarda bemor kartasi bog'lanmagan - allergiyani telefon/ism bo'yicha topamiz (hammasi bitta so'rovda)
        var allergyByKey = await BookingAllergyLookup.FindManyAsync(_uow, bookings.Select(b => ((string?)b.Phone, (string?)b.FullName)), ct);
        var bookingAllergies = bookings.ToDictionary(
            b => b.Id,
            b => allergyByKey.GetValueOrDefault(BookingAllergyLookup.Key(b.Phone, b.FullName)));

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
                Landmark = b.Landmark,
                Allergies = bookingAllergies[b.Id]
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

using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAssignmentServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Application.MedFlowServis.WalletServices;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.CourseServices.Concrete;

public class CourseService : StatusGenericHandler, ICourseService
{
    private readonly IUnitOfWork _uow;
    private readonly INurseAssignmentService _assignment;

    private readonly INotificationSender _notifications;
    private readonly INurseAvailabilityService _availability;
    private readonly PricingOptions _pricing;

    /// <summary>Pauzadan qaytganda bo'sh kun qidiriladigan eng uzoq siljish (kun).</summary>
    private const int MaxResumeSearchDays = 14;

    public CourseService(IUnitOfWork uow, INurseAssignmentService assignment, INotificationSender notifications,
        INurseAvailabilityService availability, IOptions<PricingOptions> pricing)
    {
        _uow = uow;
        _assignment = assignment;
        _notifications = notifications;
        _availability = availability;
        _pricing = pricing.Value;
    }

    public async Task<CourseDto?> CreateAsync(CreateCourseRequest request, bool requestedByPatient = false, CancellationToken ct = default)
    {
        if (request.DurationDays <= 0)
        {
            AddError("Kurs davomiyligi 0 dan katta bo'lishi kerak.");
            return null;
        }

        if (request.TimesPerDay <= 0)
        {
            AddError("Kunlik chastota 0 dan katta bo'lishi kerak.");
            return null;
        }

        if (request.DurationDays > SchedulingConstants.MaxCourseDurationDays)
        {
            AddError($"Kurs davomiyligi {SchedulingConstants.MaxCourseDurationDays} kundan oshmasligi kerak.");
            return null;
        }

        if (request.TimesPerDay > SchedulingConstants.MaxTimesPerDay)
        {
            AddError($"Kunlik chastota {SchedulingConstants.MaxTimesPerDay} martadan oshmasligi kerak.");
            return null;
        }

        if (request.StartDate.Date > ClinicClock.Today.ToDateTime(TimeOnly.MinValue).AddDays(SchedulingConstants.MaxCourseStartDaysAhead))
        {
            AddError($"Kurs boshlanishi {SchedulingConstants.MaxCourseStartDaysAhead} kundan uzoq bo'lmasligi kerak.");
            return null;
        }

        if (requestedByPatient)
        {
            var openCourses = await _uow.Courses.Query().CountAsync(c => c.PatientId == request.PatientId
                && (c.Status == CourseStatus.Pending || c.Status == CourseStatus.Active || c.Status == CourseStatus.Paused), ct);
            if (openCourses >= SchedulingConstants.MaxOpenCoursesPerPatient)
            {
                AddError($"Bir vaqtda {SchedulingConstants.MaxOpenCoursesPerPatient} tadan ortiq ochiq kurs bo'lishi mumkin emas.");
                return null;
            }
        }

        // PreferredTimes JSON'da umuman yuborilmasa null bo'lib qoladi (X-7).
        // Null'ni avval tekshiramiz, aks holda Count'da NullReferenceException -> 500 (to'g'ri javob 400).
        var preferredTimes = request.PreferredTimes;
        if (preferredTimes is null || preferredTimes.Count == 0)
        {
            AddError("Qulay vaqtlar (PreferredTimes) kiritilishi shart.");
            return null;
        }

        if (preferredTimes.Count != request.TimesPerDay)
        {
            AddError("Qulay vaqtlar soni kunlik chastotaga (TimesPerDay) teng bo'lishi kerak.");
            return null;
        }

        var patient = await _uow.Patients.GetByIdAsync(request.PatientId, ct);
        if (patient is null)
        {
            AddError($"{nameof(Patient)} (Id={request.PatientId}) topilmadi.");
            return null;
        }

        var prescription = await _uow.Prescriptions.GetByIdAsync(request.PrescriptionId, ct);
        // Retsept yo'q yoki boshqa bemorniki - bir xil xabar: boshqa bemorlarning retsept Id larini aniqlab bo'lmasin.
        if (prescription is null || prescription.PatientId != patient.Id)
        {
            AddError($"{nameof(Prescription)} (Id={request.PrescriptionId}) shu bemor uchun topilmadi.");
            return null;
        }

        // Istalgan rasm bilan kurs ochilib, hamshira vaqti band qilinmasin
        if (prescription.VerifiedAt is null)
        {
            AddError("Retsept hali hamshira tomonidan tasdiqlanmagan. Tasdiqlangandan keyin kurs ochiladi.");
            return null;
        }

        var serviceType = await _uow.ServiceTypes.GetByIdAsync(request.ServiceTypeId, ct);
        if (serviceType is null)
        {
            AddError($"{nameof(ServiceType)} (Id={request.ServiceTypeId}) topilmadi.");
            return null;
        }

        TimeSpan[] times;
        try
        {
            times = preferredTimes.Select(ParseTime).OrderBy(t => t).ToArray();
        }
        catch (FormatException ex)
        {
            AddError(ex.Message);
            return null;
        }

        // Bir xil vaqt ikki marta berilsa, hamshiraga bir vaqtda ikkita seans yozilib qolardi.
        if (times.Distinct().Count() != times.Length)
        {
            AddError("Qulay vaqtlar (PreferredTimes) takrorlanmasligi kerak.");
            return null;
        }

        var sessionTimes = new List<DateTimeOffset>();
        for (var day = 0; day < request.DurationDays; day++)
        {
            foreach (var time in times)
            {
                var dt = request.StartDate.Date.AddDays(day).Add(time);
                sessionTimes.Add(new DateTimeOffset(dt, TimeSpan.Zero));
            }
        }

        // O'tgan vaqtdagi seans darhol "Missed" bo'lib, butun kurs surilib ketardi.
        if (sessionTimes[0] <= ClinicClock.Now)
        {
            AddError("Kursning birinchi seansi o'tib ketgan vaqtga to'g'ri keladi. Boshlanish sanasi yoki vaqtini o'zgartiring.");
            return null;
        }

        // Hamshira tanlash (bandlik tekshiruvi) va seanslarni yozish bitta qulf ostida: parallel so'rov
        // shu oraliqda o'sha vaqtni egallab, hamshiraga bir vaqtda ikki ish tushib qolmasin.
        Nurse? nurse = null;
        var course = await _uow.ExecuteInTransactionAsync<TreatmentCourse?>(async () =>
        {
            await _uow.AcquireScheduleLockAsync(ct);

            nurse = await _assignment.AssignAsync(
                patient, request.DesiredNurseGender, sessionTimes, request.AssignmentMode, request.RequestedNurseId, ct,
                isHome: request.LocationType == LocationType.Home);
            if (!_assignment.IsValid)
            {
                CombineStatuses(_assignment);
                return null;
            }

            var created = new TreatmentCourse
            {
                PatientId = patient.Id,
                PrescriptionId = prescription.Id,
                PrimaryNurseId = nurse!.Id,
                ServiceTypeId = serviceType.Id,
                LocationType = request.LocationType,
                Address = request.Address,
                DurationDays = request.DurationDays,
                TimesPerDay = request.TimesPerDay,
                PreferredTimesMinutes = times.Select(t => (int)t.TotalMinutes).ToArray(),
                StartDate = request.StartDate.Date,
                TotalSessions = sessionTimes.Count,
                CompletedSessions = 0,
                Status = CourseStatus.Pending,
                CreatedAt = DateTimeOffset.UtcNow,
                // Narx kurs ochilgan paytda qotiriladi: keyin xizmat narxi yoki yo'l haqi o'zgarsa ham
                // bemor bilan kelishilgan summa o'zgarmaydi.
                PricePerSession = serviceType.PricePerSession,
                HomeVisitFee = request.LocationType == LocationType.Home ? _pricing.HomeVisitFee : 0m
            };

            for (var i = 0; i < sessionTimes.Count; i++)
            {
                created.Sessions.Add(new Session
                {
                    SeqNo = i + 1,
                    ScheduledAt = sessionTimes[i],
                    NurseId = nurse.Id,
                    Status = SessionStatus.Pending
                });
            }

            await _uow.Courses.AddAsync(created, ct);
            await _uow.SaveChangesAsync(ct);

            return created;
        }, ct);

        if (course is null || nurse is null)
        {
            return null;
        }

        // Bemorga jadval, hamshiraga yangi kurs haqida xabar (Telegram bog'langan bo'lsa)
        var place = course.LocationType == LocationType.Home
            ? $"Hamshira uyingizga keladi: {course.Address}"
            : "Muolaja klinikada.";
        var schedule = string.Join(", ", times.Select(t => $"{(int)t.TotalHours:00}:{t.Minutes:00}"));
        await _notifications.NotifyPatientAsync(patient.Id,
            $"✅ Davolash kursi ochildi (#{course.Id}).\n" +
            $"Boshlanishi: {course.StartDate:dd.MM.yyyy}, {course.DurationDays} kun, har kuni: {schedule}\n" +
            $"Jami: {course.TotalSessions} ta seans. Hamshira: {nurse.FullName}\n{place}", ct);
        await _notifications.NotifyNurseAsync(nurse.Id,
            $"🆕 Sizga yangi kurs biriktirildi (#{course.Id}): {patient.FullName}, " +
            $"{course.StartDate:dd.MM.yyyy} dan {course.DurationDays} kun, {schedule}. " +
            (course.LocationType == LocationType.Home ? $"Uyga: {course.Address}" : "Klinikada"), ct);

        return await GetByIdAsync(course.Id, ct);
    }

    public async Task<CourseDto?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var course = await _uow.Courses.Query()
            .Include(c => c.Patient)
            .Include(c => c.PrimaryNurse)
            .Include(c => c.ServiceType)
            .Include(c => c.Sessions).ThenInclude(s => s.Nurse)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        if (course is null)
        {
            AddError($"{nameof(TreatmentCourse)} (Id={id}) topilmadi.");
            return null;
        }

        return ToDto(course);
    }

    public async Task<List<CourseSummaryDto>> ListAsync(long? patientId, int? nurseId, CourseStatus? status, CancellationToken ct = default)
    {
        var query = _uow.Courses.Query();

        if (patientId is { } pid) query = query.Where(c => c.PatientId == pid);
        if (nurseId is { } nid) query = query.Where(c => c.PrimaryNurseId == nid);
        if (status is { } st) query = query.Where(c => c.Status == st);

        return await query
            .OrderByDescending(c => c.CreatedAt)
            .ProjectTo<CourseSummaryDto>()
            .ToListAsync(ct);
    }

    public async Task<CourseDto?> UpdateStatusAsync(long id, CourseStatus status, CancellationToken ct = default)
    {
        var course = await _uow.Courses.GetByIdAsync(id, ct);
        if (course is null)
        {
            AddError($"{nameof(TreatmentCourse)} (Id={id}) topilmadi.");
            return null;
        }

        if (!Enum.IsDefined(status))
        {
            AddError($"'{status}' kurs holati noto'g'ri.");
            return null;
        }

        // Yakunlangan/bekor qilingan kurs qayta ochilmaydi: uning to'lovi va seanslari allaqachon yopilgan.
        if (course.Status is CourseStatus.Done or CourseStatus.Cancelled)
        {
            AddError($"Kurs '{course.Status}' holatida - uning holatini o'zgartirib bo'lmaydi.");
            return null;
        }

        // Ruxsat etilgan o'tishlar: Pending -> Active/Paused/Done/Cancelled; Active <-> Paused;
        // Active/Paused -> Done/Cancelled. Boshlangan kursni qayta "Pending" ga qaytarib bo'lmaydi.
        if (status == CourseStatus.Pending && course.Status != CourseStatus.Pending)
        {
            AddError($"Kursni '{course.Status}' holatidan 'Pending' ga qaytarib bo'lmaydi.");
            return null;
        }

        if (status == course.Status)
        {
            return await GetByIdAsync(id, ct);
        }

        // Pauzadan qaytish: pauza paytida vaqti o'tib ketgan seanslar ilgari birdaniga "Missed" bo'lib,
        // har biri qolganlarini surib, bemorga ketma-ket xabar yuborardi. Endi qolgan seanslar bloki
        // hamshira bo'sh bo'lgan eng yaqin kelajakdagi kunga suriladi.
        if (course.Status == CourseStatus.Paused && status == CourseStatus.Active)
        {
            var shifted = await ShiftOverdueSessionsAsync(course, ct);
            if (shifted is null)
            {
                return null;
            }
        }

        if (status is CourseStatus.Done or CourseStatus.Cancelled)
        {
            var openSessions = await _uow.Sessions.Query()
                .Where(s => s.CourseId == id
                            && (s.Status == SessionStatus.Pending || s.Status == SessionStatus.Arrived || s.Status == SessionStatus.InProgress))
                .ToListAsync(ct);

            if (openSessions.Any(s => s.Status != SessionStatus.Pending))
            {
                AddError("Kursda hozir davom etayotgan seans bor. Avval uni yakunlang.");
                return null;
            }

            // Kelgusi seanslar bekor qilinadi: aks holda ular hamshira vaqtini band qilib turar,
            // keyin esa avtomatik "Missed" bo'lib bemorga ortiqcha xabar yuborilardi.
            foreach (var session in openSessions)
            {
                session.Status = SessionStatus.Cancelled;
                _uow.Sessions.Update(session);
            }
        }

        course.Status = status;
        _uow.Courses.Update(course);
        await _uow.SaveChangesAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    /// <summary>
    /// Pauzadan qaytgan kursning kutilayotgan seanslarini kelajakka suradi (agar birinchisi o'tib ketgan
    /// yoki juda yaqin bo'lsa). Surilgan kun sonini qaytaradi (0 - surish kerak emas), xato bo'lsa null.
    /// </summary>
    private async Task<int?> ShiftOverdueSessionsAsync(TreatmentCourse course, CancellationToken ct)
    {
        var minStart = ClinicClock.Now.AddMinutes(SchedulingConstants.MinPatientChangeNoticeMinutes);
        List<Session> pending = new();
        int? shiftDays = null;

        var ok = await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireScheduleLockAsync(ct);

            pending = await _uow.Sessions.Query()
                .Where(s => s.CourseId == course.Id && s.Status == SessionStatus.Pending)
                .OrderBy(s => s.ScheduledAt)
                .ToListAsync(ct);
            if (pending.Count == 0 || pending[0].ScheduledAt >= minStart)
            {
                shiftDays = 0;
                return true;
            }

            // Birinchi seans minStart dan keyin bo'ladigan eng kichik butun kun
            var firstDays = (int)Math.Ceiling((minStart - pending[0].ScheduledAt).TotalDays);
            var isHome = course.LocationType == LocationType.Home;
            for (var days = firstDays; days <= firstDays + MaxResumeSearchDays; days++)
            {
                var allFree = true;
                foreach (var group in pending.GroupBy(s => s.NurseId))
                {
                    var times = group.Select(s => s.ScheduledAt.AddDays(days)).ToList();
                    if (!await _availability.IsAvailableForAllAsync(group.Key, times, ct, excludeCourseId: course.Id, newIsHome: isHome))
                    {
                        allFree = false;
                        break;
                    }
                }

                if (allFree)
                {
                    shiftDays = days;
                    break;
                }
            }

            if (shiftDays is null)
            {
                return false;
            }

            foreach (var s in pending)
            {
                s.ScheduledAt = s.ScheduledAt.AddDays(shiftDays.Value);
                s.ReminderSentAt = null;
                _uow.Sessions.Update(s);
            }

            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (!ok)
        {
            AddError($"Kursni davom ettirib bo'lmadi: yaqin {MaxResumeSearchDays} kun ichida hamshiraning qolgan seanslar uchun bo'sh vaqti yo'q. " +
                     "Seanslarni qo'lda qayta rejalashtiring yoki boshqa hamshira tayinlang.");
            return null;
        }

        if (shiftDays > 0)
        {
            var text = $"▶️ Kurs #{course.Id} davom ettirildi. Qolgan {pending.Count} ta seans {shiftDays} kunga surildi.\n" +
                       $"Keyingi seans: {pending[0].ScheduledAt:dd.MM.yyyy HH:mm}";
            await _notifications.NotifyPatientAsync(course.PatientId, text, ct);
            foreach (var nurseId in pending.Select(s => s.NurseId).Distinct())
            {
                await _notifications.NotifyNurseAsync(nurseId, text, ct);
            }
        }

        return shiftDays;
    }

    public async Task<CourseWalletSummaryDto?> GetWalletSummaryAsync(long courseId, CancellationToken ct = default)
    {
        var course = await _uow.Courses.GetByIdAsync(courseId, ct);
        if (course is null)
        {
            AddError($"{nameof(TreatmentCourse)} (Id={courseId}) topilmadi.");
            return null;
        }

        // Shu kursga tegishli yozuvlar: hali hal qilinmagan (ochiq) shkaf qoldig'i + shu kurs yakunida
        // hal qilinganlari. Ilgari bemorning barcha kurslaridagi yozuvlar qaytardi.
        var dtos = await _uow.WalletEntries.Query()
            .Where(w => w.PatientId == course.PatientId
                        && (w.SettledCourseId == courseId || (w.SettledCourseId == null && w.RemainingQty > 0)))
            .OrderBy(w => w.PurchasedAt)
            .ProjectTo<WalletEntryDto>()
            .ToListAsync(ct);

        return new CourseWalletSummaryDto { Entries = dtos };
    }

    private static TimeSpan ParseTime(string raw)
    {
        if (!TimeOnly.TryParseExact(raw, "HH:mm", CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var time))
        {
            throw new FormatException($"'{raw}' vaqt formati noto'g'ri, 'HH:mm' formatida bo'lishi kerak.");
        }

        return time.ToTimeSpan();
    }

    private CourseDto ToDto(TreatmentCourse c) => EntityProjection<TreatmentCourse, CourseDto>.Map(c);
}

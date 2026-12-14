using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAssignmentServices.Concrete;
using MedFlow.Application.MedFlowServis.WalletServices;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.CourseServices.Concrete;

public class CourseService : StatusGenericHandler, ICourseService
{
    private readonly IUnitOfWork _uow;
    private readonly INurseAssignmentService _assignment;

    private readonly INotificationSender _notifications;

    public CourseService(IUnitOfWork uow, INurseAssignmentService assignment, INotificationSender notifications)
    {
        _uow = uow;
        _assignment = assignment;
        _notifications = notifications;
    }

    public async Task<CourseDto?> CreateAsync(CreateCourseRequest request, CancellationToken ct = default)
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
        if (prescription is null)
        {
            AddError($"{nameof(Prescription)} (Id={request.PrescriptionId}) topilmadi.");
            return null;
        }

        if (prescription.PatientId != patient.Id)
        {
            AddError("Retsept shu bemorga tegishli emas.");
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

        var nurse = await _assignment.AssignAsync(
            patient, request.DesiredNurseGender, sessionTimes, request.AssignmentMode, request.RequestedNurseId, ct,
            isHome: request.LocationType == LocationType.Home);
        if (!_assignment.IsValid)
        {
            CombineStatuses(_assignment);
            return null;
        }

        var course = new TreatmentCourse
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
            CreatedAt = DateTimeOffset.UtcNow
        };

        for (var i = 0; i < sessionTimes.Count; i++)
        {
            course.Sessions.Add(new Session
            {
                SeqNo = i + 1,
                ScheduledAt = sessionTimes[i],
                NurseId = nurse.Id,
                Status = SessionStatus.Pending
            });
        }

        await _uow.Courses.AddAsync(course, ct);
        await _uow.SaveChangesAsync(ct);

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

    public async Task<CourseWalletSummaryDto?> GetWalletSummaryAsync(long courseId, CancellationToken ct = default)
    {
        var course = await _uow.Courses.GetByIdAsync(courseId, ct);
        if (course is null)
        {
            AddError($"{nameof(TreatmentCourse)} (Id={courseId}) topilmadi.");
            return null;
        }

        var dtos = await _uow.WalletEntries.Query()
            .Where(w => w.PatientId == course.PatientId)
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

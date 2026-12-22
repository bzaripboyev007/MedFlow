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

public partial class SessionService : StatusGenericHandler, ISessionService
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

    private async Task<Session?> LoadSessionAsync(long id, CancellationToken ct)
    {
        return await _uow.Sessions.Query()
            .Include(s => s.Nurse)
            .Include(s => s.Course)
            .FirstOrDefaultAsync(s => s.Id == id, ct);
    }
}

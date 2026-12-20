using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.FeedbackServices.Concrete;

public class FeedbackService : StatusGenericHandler, IFeedbackService
{
    /// <summary>Reyting oxirgi shuncha baho o'rtachasi.</summary>
    private const int RatingWindow = 50;

    /// <summary>Shu va undan past baho - adminga darhol xabar.</summary>
    private const int ComplaintScore = 2;

    private readonly IUnitOfWork _uow;
    private readonly INotificationSender _notifications;

    public FeedbackService(IUnitOfWork uow, INotificationSender notifications)
    {
        _uow = uow;
        _notifications = notifications;
    }

    public async Task<NurseFeedbackDto?> SubmitForBookingAsync(long bookingId, SubmitFeedbackRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Score is < 1 or > 5)
        {
            AddError("Baho 1 dan 5 gacha bo'lishi kerak.");
            return null;
        }

        var comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        if (comment is { Length: > 1000 })
        {
            AddError("Izoh 1000 belgidan oshmasin.");
            return null;
        }

        var booking = await _uow.Bookings.Query()
            .Include(b => b.Nurse)
            .FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null)
        {
            AddError($"Bron (Id={bookingId}) topilmadi.");
            return null;
        }

        // Faqat bron egasi (telefon raqami bo'yicha) baholay oladi
        var userPhone = await _uow.Users.Query().Where(u => u.Id == userId).Select(u => u.PhoneNumber).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(userPhone) || !SamePhone(userPhone, booking.Phone))
        {
            AddError("Faqat o'z broningizni baholay olasiz.");
            return null;
        }

        var problem = await CheckBookingAsync(booking, ct);
        if (problem is not null)
        {
            AddError(problem);
            return null;
        }

        var feedback = await SaveAsync(booking.NurseId, booking.Id, null, request.Score, comment, FeedbackSource.Web,
            booking.FullName, booking.Nurse?.FullName, ct);
        if (feedback is null)
        {
            AddError("Bu tashrif allaqachon baholangan.");
            return null;
        }

        return (await ListQuery().Where(f => f.Id == feedback.Id).ToListAsync(ct)).FirstOrDefault();
    }

    public async Task<string> SubmitFromTelegramAsync(string kind, long id, int score, long chatId, CancellationToken ct = default)
    {
        if (score is < 1 or > 5) return "Baho noto'g'ri.";

        var chatPhone = await _uow.TelegramLinks.Query()
            .Where(l => l.ChatId == chatId)
            .Select(l => l.PhoneNumber)
            .FirstOrDefaultAsync(ct);
        if (chatPhone is null) return "Raqamingiz botga ulanmagan.";

        if (kind == FeedbackButtons.BookingKind)
        {
            var booking = await _uow.Bookings.Query()
                .Include(b => b.Nurse)
                .FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
            if (booking is null || !SamePhone(chatPhone, booking.Phone)) return "Bron topilmadi.";

            var problem = await CheckBookingAsync(booking, ct);
            if (problem is not null) return problem;

            var saved = await SaveAsync(booking.NurseId, booking.Id, null, score, null, FeedbackSource.Telegram,
                booking.FullName, booking.Nurse?.FullName, ct);
            return saved is null ? "Bu tashrif allaqachon baholangan." : ThankYou(score);
        }

        if (kind == FeedbackButtons.CourseKind)
        {
            var course = await _uow.Courses.Query()
                .Where(c => c.Id == id)
                .Select(c => new
                {
                    c.Id,
                    c.Status,
                    c.PrimaryNurseId,
                    NurseName = c.PrimaryNurse.FullName,
                    PatientName = c.Patient.FullName,
                    c.Patient.Phone,
                    ParentPhone = c.Patient.Parent != null ? c.Patient.Parent.Phone : null
                })
                .FirstOrDefaultAsync(ct);
            if (course is null || !(SamePhone(chatPhone, course.Phone) || SamePhone(chatPhone, course.ParentPhone)))
                return "Kurs topilmadi.";
            if (course.Status != CourseStatus.Done) return "Kurs hali yakunlanmagan.";
            if (await _uow.NurseFeedbacks.Query().AnyAsync(f => f.CourseId == course.Id, ct)) return "Bu kurs allaqachon baholangan.";

            var saved = await SaveAsync(course.PrimaryNurseId, null, course.Id, score, null, FeedbackSource.Telegram,
                course.PatientName, course.NurseName, ct);
            return saved is null ? "Bu kurs allaqachon baholangan." : ThankYou(score);
        }

        return "Noma'lum so'rov.";
    }

    public Task<List<NurseFeedbackDto>> ListAsync(int? nurseId, int take = 50, CancellationToken ct = default)
    {
        var query = ListQuery();
        if (nurseId is not null) query = query.Where(f => f.NurseId == nurseId);
        return query.Take(Math.Clamp(take, 1, 200)).ToListAsync(ct);
    }

    private IQueryable<NurseFeedbackDto> ListQuery()
        => _uow.NurseFeedbacks.Query()
            .AsNoTracking()
            .OrderByDescending(f => f.Id)
            .Select(f => new NurseFeedbackDto
            {
                Id = f.Id,
                NurseId = f.NurseId,
                NurseName = f.Nurse.FullName,
                BookingId = f.BookingId,
                CourseId = f.CourseId,
                PatientName = f.Booking != null ? f.Booking.FullName : f.Course != null ? f.Course.Patient.FullName : null,
                Score = f.Score,
                Comment = f.Comment,
                Source = f.Source,
                CreatedAt = f.CreatedAt,
            });

    private async Task<string?> CheckBookingAsync(Booking booking, CancellationToken ct)
    {
        if (booking.StatusId != StatusIdConst.FINISHED) return "Faqat yakunlangan tashrifni baholash mumkin.";
        if (await _uow.NurseFeedbacks.Query().AnyAsync(f => f.BookingId == booking.Id, ct)) return "Bu tashrif allaqachon baholangan.";
        return null;
    }

    /// <summary>Bahoni saqlaydi, hamshira reytingini qayta hisoblaydi, past bahoda adminga xabar beradi. Takror bo'lsa null.</summary>
    private async Task<NurseFeedback?> SaveAsync(int nurseId, long? bookingId, long? courseId, int score, string? comment,
        FeedbackSource source, string? patientName, string? nurseName, CancellationToken ct)
    {
        var feedback = new NurseFeedback
        {
            NurseId = nurseId,
            BookingId = bookingId,
            CourseId = courseId,
            Score = score,
            Comment = comment,
            Source = source,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        await _uow.NurseFeedbacks.AddAsync(feedback, ct);

        try
        {
            await _uow.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            _uow.NurseFeedbacks.Remove(feedback);

            // Faqat unique index (parallel ikkinchi baho, masalan tugma ikki marta bosilgan) "takror" deb
            // qaytariladi. Boshqa xatolar (baza uzilishi va h.k.) yashirilmaydi - yuqoriga uzatiladi.
            var duplicate = await _uow.NurseFeedbacks.Query().AnyAsync(f =>
                (bookingId != null && f.BookingId == bookingId) || (courseId != null && f.CourseId == courseId), ct);
            if (duplicate)
            {
                return null;
            }

            throw;
        }

        await RecalculateRatingAsync(nurseId, ct);

        if (score <= ComplaintScore)
        {
            var target = bookingId is not null ? $"bron #{bookingId}" : $"kurs #{courseId}";
            await _notifications.NotifyAdminsAsync(
                $"⚠️ Past baho: {score}⭐\nHamshira: {nurseName}\nBemor: {patientName} ({target})" +
                (comment is null ? string.Empty : $"\nIzoh: {comment}"), ct);
        }

        return feedback;
    }

    private async Task RecalculateRatingAsync(int nurseId, CancellationToken ct)
    {
        var nurse = await _uow.Nurses.GetByIdAsync(nurseId, ct);
        if (nurse is null) return;

        var scores = await _uow.NurseFeedbacks.Query()
            .Where(f => f.NurseId == nurseId)
            .OrderByDescending(f => f.Id)
            .Take(RatingWindow)
            .Select(f => f.Score)
            .ToListAsync(ct);

        nurse.Rating = scores.Count == 0 ? 0 : Math.Round((decimal)scores.Average(), 2);
        _uow.Nurses.Update(nurse);
        await _uow.SaveChangesAsync(ct);
    }

    private static bool SamePhone(string? a, string? b) => PhoneNumberNormalizer.SameNumber(a, b);

    private static string ThankYou(int score)
        => score <= ComplaintScore
            ? $"Bahoyingiz qabul qilindi: {new string('⭐', score)}\nNoqulaylik uchun uzr so'raymiz - administrator siz bilan bog'lanadi."
            : $"Rahmat! Bahoyingiz: {new string('⭐', score)}";
}

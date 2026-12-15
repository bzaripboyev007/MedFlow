using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.FeedbackServices;

public class SubmitFeedbackRequest
{
    /// <summary>1..5</summary>
    public int Score { get; set; }
    public string? Comment { get; set; }
}

public class NurseFeedbackDto
{
    public long Id { get; set; }
    public int NurseId { get; set; }
    public string NurseName { get; set; } = null!;
    public long? BookingId { get; set; }
    public long? CourseId { get; set; }

    /// <summary>Bemor (bron egasi yoki kurs bemori).</summary>
    public string? PatientName { get; set; }
    public int Score { get; set; }
    public string? Comment { get; set; }
    public FeedbackSource Source { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Bron DTO'lariga bahoni qo'shish uchun (ro'yxatda bitta so'rov bilan to'ldiriladi).</summary>
public interface IHaveBookingFeedback
{
    long Id { get; }
    int? FeedbackScore { get; set; }
    string? FeedbackComment { get; set; }
}

/// <summary>Telegram'dagi ⭐1..⭐5 tugmalari. callback_data: "fb:b:{bookingId}:{score}" yoki "fb:c:{courseId}:{score}".</summary>
public static class FeedbackButtons
{
    public const string Prefix = "fb";
    public const string BookingKind = "b";
    public const string CourseKind = "c";

    public static IReadOnlyList<IReadOnlyList<NotificationButton>> For(string kind, long id)
        => new[]
        {
            Enumerable.Range(1, 5)
                .Select(s => new NotificationButton($"{s}⭐", $"{Prefix}:{kind}:{id}:{s}"))
                .ToArray()
        };
}

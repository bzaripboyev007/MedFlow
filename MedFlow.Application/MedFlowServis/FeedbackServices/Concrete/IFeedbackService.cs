using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.FeedbackServices.Concrete;

public interface IFeedbackService : IStatusGeneric
{
    /// <summary>Saytdan: bemor o'z yakunlangan bronini baholaydi.</summary>
    Task<NurseFeedbackDto?> SubmitForBookingAsync(long bookingId, SubmitFeedbackRequest request, long userId, CancellationToken ct = default);

    /// <summary>Telegram tugmasidan. Foydalanuvchiga ko'rsatiladigan javob matnini qaytaradi.</summary>
    Task<string> SubmitFromTelegramAsync(string kind, long id, int score, long chatId, CancellationToken ct = default);

    /// <summary>Hamshiraning baholari (yangilari birinchi). nurseId null - hammasi.</summary>
    Task<List<NurseFeedbackDto>> ListAsync(int? nurseId, int take = 50, CancellationToken ct = default);
}

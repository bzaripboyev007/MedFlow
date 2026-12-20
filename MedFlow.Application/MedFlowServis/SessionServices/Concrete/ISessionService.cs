using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.SessionServices.Concrete;

public interface ISessionService : IStatusGeneric
{
    Task<SessionDto?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<List<SessionDto>> ListByCourseAsync(long courseId, CancellationToken ct = default);
    Task<SessionDto?> ArriveAsync(long sessionId, CancellationToken ct = default);
    Task<SessionDto?> CompleteAsync(long sessionId, string? notes, CancellationToken ct = default);
    Task<SessionDto?> MarkMissedAsync(long sessionId, CancellationToken ct = default);
    Task<List<MedicineIssueDto>> IssueMedicineAsync(long sessionId, int medicineId, int quantity, bool allergyAcknowledged = false, CancellationToken ct = default);
    Task<int> SweepMissedSessionsAsync(CancellationToken ct = default);

    /// <summary>Bemor iltimosi: seans (va keyingilari) hamshira bo'sh bo'lgan eng yaqin kunga suriladi.</summary>
    /// <param name="byStaff">Admin ko'chirsa - bemorning ko'chirish limiti qo'llanmaydi va sanalmaydi.</param>
    Task<SessionDto?> PostponeAsync(long sessionId, bool byStaff = false, CancellationToken ct = default);

    /// <summary>Telegram "🔁 Ko'chirish" tugmasidan: chat egasi tekshiriladi, javob matni qaytadi.</summary>
    Task<string> PostponeFromTelegramAsync(long sessionId, long chatId, CancellationToken ct = default);

    /// <summary>Hamshiraning shu kundagi tashriflari (kurs seanslari + onlayn bronlar), vaqt bo'yicha.</summary>
    Task<List<NurseDayItemDto>> GetNurseDayAsync(int nurseId, DateOnly day, CancellationToken ct = default);
}

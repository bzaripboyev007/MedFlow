namespace MedFlow.Application.MedFlowServis.ReminderServices.Concrete;

/// <summary>Telegram eslatmalari: tashrifdan oldin bemorga, ertalab hamshiraga jadval, adminga ombor holati.</summary>
public interface IReminderService
{
    /// <summary>Keyingi <paramref name="lead"/> ichidagi seans va bronlar uchun bemorga eslatma. Qaytaradi - yuborilganlar soni.</summary>
    Task<int> SendUpcomingVisitRemindersAsync(TimeSpan lead, CancellationToken ct = default);

    /// <summary>Har bir hamshiraga bugungi tashriflar ro'yxati (seanslar + bronlar). Qaytaradi - xabar olgan hamshiralar soni.</summary>
    Task<int> SendNurseDailyAgendaAsync(CancellationToken ct = default);

    /// <summary>Adminlarga kam qolgan va muddati yaqin dorilar. Hammasi joyida bo'lsa - xabar yuborilmaydi.</summary>
    Task<bool> SendAdminStockDigestAsync(CancellationToken ct = default);
}

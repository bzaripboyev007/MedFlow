namespace MedFlow.Application.Common.Interfaces;

/// <summary>
/// Bemor/hamshira/adminga xabar yuborish abstraksiyasi. Xabar telefon raqamiga bog'langan
/// Telegram chatga ketadi (bot orqali). Chat topilmasa yoki xato bo'lsa - faqat log yoziladi,
/// asosiy amal (bron, seans, to'lov) hech qachon xabar sababli to'xtamaydi.
/// Qaytadigan qiymat: Telegram xabarni qabul qilgan bo'lsa true.
/// </summary>
public interface INotificationSender
{
    /// <summary>Bemorga (bola bo'lsa va o'z telefoni bo'lmasa - ota-onasiga).</summary>
    Task<bool> NotifyPatientAsync(long patientId, string message, CancellationToken ct = default);

    Task<bool> NotifyNurseAsync(int nurseId, string message, CancellationToken ct = default);

    /// <summary>Hamshiraga tugmali xabar (masalan, yangi bron - "Qabul qildim").</summary>
    Task<bool> NotifyNurseAsync(int nurseId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default);

    /// <summary>To'g'ridan-to'g'ri telefon raqamiga (masalan, onlayn bron - bemor kartasi bo'lmasligi mumkin).</summary>
    Task<bool> NotifyPhoneAsync(string? phone, string message, CancellationToken ct = default);

    /// <summary>Telefon raqamiga tugmali xabar (masalan, baholash ⭐1..⭐5).</summary>
    Task<bool> NotifyPhoneAsync(string? phone, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default);

    /// <summary>Bemorga tugmali xabar.</summary>
    Task<bool> NotifyPatientAsync(long patientId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default);

    /// <summary>
    /// Bu raqamning Telegram chati adminniki ham bo'lsa true (admin o'z raqamiga bron qilgan) -
    /// bitta chatga bir xil xabar ikki marta bormasligi uchun.
    /// </summary>
    Task<bool> IsAdminChatAsync(string? phone, CancellationToken ct = default);

    /// <summary>Barcha adminlarga.</summary>
    Task<bool> NotifyAdminsAsync(string message, CancellationToken ct = default);
}

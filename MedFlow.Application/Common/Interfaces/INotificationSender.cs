namespace MedFlow.Application.Common.Interfaces;

/// <summary>
/// Bemor/hamshira/adminga xabar yuborish abstraksiyasi. Xabar telefon raqamiga bog'langan
/// Telegram chatga ketadi (bot orqali). Chat topilmasa yoki xato bo'lsa - faqat log yoziladi,
/// asosiy amal (bron, seans, to'lov) hech qachon xabar sababli to'xtamaydi.
/// </summary>
public interface INotificationSender
{
    /// <summary>Bemorga (bola bo'lsa va o'z telefoni bo'lmasa - ota-onasiga).</summary>
    Task NotifyPatientAsync(long patientId, string message, CancellationToken ct = default);

    Task NotifyNurseAsync(int nurseId, string message, CancellationToken ct = default);

    /// <summary>Hamshiraga tugmali xabar (masalan, yangi bron - "Qabul qildim").</summary>
    Task NotifyNurseAsync(int nurseId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default);

    /// <summary>To'g'ridan-to'g'ri telefon raqamiga (masalan, onlayn bron - bemor kartasi bo'lmasligi mumkin).</summary>
    Task NotifyPhoneAsync(string? phone, string message, CancellationToken ct = default);

    /// <summary>Telefon raqamiga tugmali xabar (masalan, baholash ⭐1..⭐5).</summary>
    Task NotifyPhoneAsync(string? phone, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default);

    /// <summary>Bemorga tugmali xabar.</summary>
    Task NotifyPatientAsync(long patientId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default);

    /// <summary>Barcha adminlarga.</summary>
    Task NotifyAdminsAsync(string message, CancellationToken ct = default);
}

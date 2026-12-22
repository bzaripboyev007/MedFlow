using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedFlow.Infrastructure.Notifications;

/// <summary>
/// Xabarni telefon raqamiga bog'langan Telegram chatga yuboradi (TelegramLink: bot'ga /start bosib
/// kontakt ulashgan foydalanuvchi). Bog'lanmagan bo'lsa - faqat log. Hech qachon istisno tashlamaydi.
/// </summary>
public class TelegramNotificationSender : INotificationSender
{
    private readonly IUnitOfWork _uow;
    private readonly ITelegramOtpSender _telegram;
    private readonly ILogger<TelegramNotificationSender> _logger;

    public TelegramNotificationSender(IUnitOfWork uow, ITelegramOtpSender telegram, ILogger<TelegramNotificationSender> logger)
    {
        _uow = uow;
        _telegram = telegram;
        _logger = logger;
    }

    public Task NotifyPatientAsync(long patientId, string message, CancellationToken ct = default)
        => NotifyPatientAsync(patientId, message, Array.Empty<IReadOnlyList<NotificationButton>>(), ct);

    public async Task NotifyPatientAsync(long patientId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
    {
        await SafeAsync($"Patient {patientId}", message, async () =>
        {
            var patient = await _uow.Patients.Query()
                .Where(p => p.Id == patientId)
                .Select(p => new { p.Phone, ParentPhone = p.Parent != null ? p.Parent.Phone : null })
                .FirstOrDefaultAsync(ct);

            var phone = string.IsNullOrWhiteSpace(patient?.Phone) ? patient?.ParentPhone : patient.Phone;
            return await SendToPhoneAsync(phone, message, ct, buttons);
        });
    }

    public async Task NotifyNurseAsync(int nurseId, string message, CancellationToken ct = default)
    {
        await SafeAsync($"Nurse {nurseId}", message, async () =>
        {
            var phone = await _uow.Nurses.Query()
                .Where(n => n.Id == nurseId)
                .Select(n => n.Phone)
                .FirstOrDefaultAsync(ct);

            return await SendToPhoneAsync(phone, message, ct);
        });
    }

    public async Task NotifyNurseAsync(int nurseId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
    {
        await SafeAsync($"Nurse {nurseId}", message, async () =>
        {
            var phone = await _uow.Nurses.Query()
                .Where(n => n.Id == nurseId)
                .Select(n => n.Phone)
                .FirstOrDefaultAsync(ct);

            return await SendToPhoneAsync(phone, message, ct, buttons);
        });
    }

    public Task NotifyPhoneAsync(string? phone, string message, CancellationToken ct = default)
        => SafeAsync($"Phone {phone}", message, () => SendToPhoneAsync(phone, message, ct));

    public Task NotifyPhoneAsync(string? phone, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
        => SafeAsync($"Phone {phone}", message, () => SendToPhoneAsync(phone, message, ct, buttons));

    public async Task NotifyAdminsAsync(string message, CancellationToken ct = default)
    {
        await SafeAsync("Admins", message, async () =>
        {
            var phones = await _uow.Users.Query()
                .Where(u => u.Role == UserRole.Admin)
                .Select(u => u.PhoneNumber)
                .ToListAsync(ct);

            var sent = false;
            foreach (var phone in phones)
            {
                sent |= await SendToPhoneAsync(phone, message, ct);
            }

            return sent;
        });
    }

    /// <summary>Telefon -> chat_id -> sendMessage. Yuborilgan bo'lsa true.</summary>
    private async Task<bool> SendToPhoneAsync(string? phone, string message, CancellationToken ct,
        IReadOnlyList<IReadOnlyList<NotificationButton>>? buttons = null)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return false;
        }

        var forms = PhoneNumberNormalizer.StorageForms(phone);
        var chatId = await _uow.TelegramLinks.Query()
            .Where(l => forms.Contains(l.PhoneNumber))
            .OrderByDescending(l => l.LinkedAt)
            .Select(l => (long?)l.ChatId)
            .FirstOrDefaultAsync(ct);

        if (chatId is null) return false;
        return buttons is { Count: > 0 }
            ? await _telegram.SendMessageAsync(chatId.Value, message, buttons, ct)
            : await _telegram.SendMessageAsync(chatId.Value, message, ct);
    }

    /// <summary>"Phone +998901234567" -> "Phone ***4567": logda to'liq telefon raqami qolmasin.</summary>
    private static string MaskTarget(string target)
    {
        const string prefix = "Phone ";
        if (!target.StartsWith(prefix, StringComparison.Ordinal)) return target;
        var phone = target[prefix.Length..];
        return prefix + (phone.Length > 4 ? "***" + phone[^4..] : "***");
    }

    private async Task SafeAsync(string target, string message, Func<Task<bool>> send)
    {
        try
        {
            if (!await send())
            {
                // Xabar matni (ism, manzil, chek, dorilar) va telefon logga yozilmaydi: loglar diskda
                // 30 kun saqlanadi va bemor ma'lumoti u yerga tushmasligi kerak.
                _logger.LogDebug("[Notify -> {Target}] yuborilmadi (Telegram bog'lanmagan), {Length} belgi.", MaskTarget(target), message.Length);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[Notify -> {Target}] xatolik ({Length} belgili xabar).", MaskTarget(target), message.Length);
        }
    }
}

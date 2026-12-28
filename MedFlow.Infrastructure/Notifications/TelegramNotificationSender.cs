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

    public Task<bool> NotifyPatientAsync(long patientId, string message, CancellationToken ct = default)
        => NotifyPatientAsync(patientId, message, Array.Empty<IReadOnlyList<NotificationButton>>(), ct);

    public Task<bool> NotifyPatientAsync(long patientId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
    {
        return SafeAsync($"Patient {patientId}", message, async () =>
        {
            var patient = await _uow.Patients.Query()
                .Where(p => p.Id == patientId)
                .Select(p => new { p.Phone, ParentPhone = p.Parent != null ? p.Parent.Phone : null })
                .FirstOrDefaultAsync(ct);

            var phone = string.IsNullOrWhiteSpace(patient?.Phone) ? patient?.ParentPhone : patient.Phone;
            return await SendToPhoneAsync(phone, message, ct, buttons);
        });
    }

    public Task<bool> NotifyNurseAsync(int nurseId, string message, CancellationToken ct = default)
    {
        return SafeAsync($"Nurse {nurseId}", message, async () =>
        {
            var phone = await _uow.Nurses.Query()
                .Where(n => n.Id == nurseId)
                .Select(n => n.Phone)
                .FirstOrDefaultAsync(ct);

            return await SendToPhoneAsync(phone, message, ct);
        });
    }

    public Task<bool> NotifyNurseAsync(int nurseId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
    {
        return SafeAsync($"Nurse {nurseId}", message, async () =>
        {
            var phone = await _uow.Nurses.Query()
                .Where(n => n.Id == nurseId)
                .Select(n => n.Phone)
                .FirstOrDefaultAsync(ct);

            return await SendToPhoneAsync(phone, message, ct, buttons);
        });
    }

    public Task<bool> NotifyPhoneAsync(string? phone, string message, CancellationToken ct = default)
        => SafeAsync($"Phone {phone}", message, () => SendToPhoneAsync(phone, message, ct));

    public Task<bool> NotifyPhoneAsync(string? phone, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
        => SafeAsync($"Phone {phone}", message, () => SendToPhoneAsync(phone, message, ct, buttons));

    public Task<bool> NotifyAdminsAsync(string message, CancellationToken ct = default)
    {
        return SafeAsync("Admins", message, async () =>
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

    public async Task<bool> IsAdminChatAsync(string? phone, CancellationToken ct = default)
    {
        try
        {
            if (await FindChatIdAsync(phone, ct) is not { } chatId) return false;

            var adminPhones = await _uow.Users.Query()
                .Where(u => u.Role == UserRole.Admin)
                .Select(u => u.PhoneNumber)
                .ToListAsync(ct);
            foreach (var adminPhone in adminPhones)
            {
                if (await FindChatIdAsync(adminPhone, ct) == chatId) return true;
            }

            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Aniqlab bo'lmasa - xabar yo'qolgandan ko'ra ikki marta borgani yaxshi
            _logger.LogWarning(ex, "Admin chatini aniqlab bo'lmadi.");
            return false;
        }
    }

    /// <summary>Raqamga oxirgi bog'langan chat. Bog'lanmagan bo'lsa null.</summary>
    private async Task<long?> FindChatIdAsync(string? phone, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;

        var forms = PhoneNumberNormalizer.StorageForms(phone);
        return await _uow.TelegramLinks.Query()
            .Where(l => forms.Contains(l.PhoneNumber))
            .OrderByDescending(l => l.LinkedAt)
            .Select(l => (long?)l.ChatId)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Telefon -> chat_id -> sendMessage. Yuborilgan bo'lsa true.</summary>
    private async Task<bool> SendToPhoneAsync(string? phone, string message, CancellationToken ct,
        IReadOnlyList<IReadOnlyList<NotificationButton>>? buttons = null)
    {
        var chatId = await FindChatIdAsync(phone, ct);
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

    private async Task<bool> SafeAsync(string target, string message, Func<Task<bool>> send)
    {
        try
        {
            if (await send()) return true;

            // Xabar matni (ism, manzil, chek, dorilar) va telefon logga yozilmaydi: loglar diskda
            // 30 kun saqlanadi va bemor ma'lumoti u yerga tushmasligi kerak.
            _logger.LogDebug("[Notify -> {Target}] yuborilmadi (Telegram bog'lanmagan), {Length} belgi.", MaskTarget(target), message.Length);
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[Notify -> {Target}] xatolik ({Length} belgili xabar).", MaskTarget(target), message.Length);
            return false;
        }
    }
}

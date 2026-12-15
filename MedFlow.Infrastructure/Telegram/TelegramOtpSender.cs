using System.Net.Http.Json;
using MedFlow.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MedFlow.Infrastructure.Telegram;

/// <summary>Telegram Bot API (sendMessage) orqali xabar yuboradi.</summary>
public class TelegramOtpSender : ITelegramOtpSender
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<TelegramOtpSender> _logger;
    private readonly string? _botToken;

    public TelegramOtpSender(HttpClient httpClient, IConfiguration configuration, ILogger<TelegramOtpSender> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        _botToken = configuration["Telegram:BotToken"];
    }

    public Task<bool> SendMessageAsync(long chatId, string text, CancellationToken ct = default)
        => PostAsync(chatId, new { chat_id = chatId, text }, ct);

    public Task<bool> SendMessageAsync(long chatId, string text, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
        => PostAsync(chatId, new
        {
            chat_id = chatId,
            text,
            reply_markup = new
            {
                inline_keyboard = buttons.Select(row => row.Select(b => new { text = b.Text, callback_data = b.CallbackData }).ToArray()).ToArray()
            }
        }, ct);

    private async Task<bool> PostAsync(long chatId, object payload, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_botToken))
        {
            _logger.LogWarning("Telegram:BotToken sozlanmagan - xabar yuborilmadi (chatId={ChatId}).", chatId);
            return false;
        }

        try
        {
            var response = await _httpClient.PostAsJsonAsync(
                $"https://api.telegram.org/bot{_botToken}/sendMessage",
                payload,
                ct);

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                _logger.LogWarning("Telegram sendMessage muvaffaqiyatsiz (chatId={ChatId}): {Body}", chatId, body);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Telegram sendMessage'da xatolik (chatId={ChatId}).", chatId);
            return false;
        }
    }
}

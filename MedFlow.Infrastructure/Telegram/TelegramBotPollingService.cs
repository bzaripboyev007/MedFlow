using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.MedFlowServis.FeedbackServices;
using MedFlow.Application.MedFlowServis.FeedbackServices.Concrete;
using MedFlow.Application.MedFlowServis.BookingServices.Concrete;
using MedFlow.Application.MedFlowServis.SessionServices.Concrete;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MedFlow.Infrastructure.Telegram;

/// <summary>
/// Telegram botni "long polling" usulida tinglaydi: foydalanuvchi /start bosganda
/// telefon raqamini ulashishni so'raydi, kontakt kelganda TELEGRAM_LINKS jadvaliga yozadi.
/// Webhook o'rniga polling ishlatiladi — lokal (localhost) muhitda ommaviy URL shart emas.
/// </summary>
public class TelegramBotPollingService : BackgroundService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDistributedLock _lock;
    private readonly ILogger<TelegramBotPollingService> _logger;
    private readonly string? _botToken;
    private readonly string? _miniAppUrl;
    private long _offset;

    public TelegramBotPollingService(
        IHttpClientFactory httpClientFactory,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        IDistributedLock distributedLock,
        ILogger<TelegramBotPollingService> logger)
    {
        _lock = distributedLock;
        _httpClientFactory = httpClientFactory;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _botToken = configuration["Telegram:BotToken"];

        // Telegram Mini App'ni faqat HTTPS manzildan ochadi: boshqa manzil bo'lsa tugmalarni umuman chiqarmaymiz.
        var miniAppUrl = configuration["Telegram:MiniAppUrl"];
        _miniAppUrl = Uri.TryCreate(miniAppUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? miniAppUrl
            : null;
        if (!string.IsNullOrWhiteSpace(miniAppUrl) && _miniAppUrl is null)
        {
            _logger.LogWarning("Telegram:MiniAppUrl HTTPS emas - Mini App tugmasi qo'shilmadi.");
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(_botToken))
        {
            _logger.LogWarning("Telegram:BotToken sozlanmagan - bot tinglash xizmati ishga tushmadi.");
            return;
        }

        var http = _httpClientFactory.CreateClient(nameof(TelegramBotPollingService));

        // Bitta bot tokeni bilan faqat bitta jarayon getUpdates qila oladi (aks holda Telegram 409 beradi
        // va yangilanishlar nusxalar orasida bo'linib ketadi). API bir nechta nusxada ishlasa, qulfni olgan
        // nusxa tinglaydi, qolganlari kutib turadi va u to'xtasa o'rnini egallaydi.
        IHeldLock? held = null;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (held is null || !await held.IsHeldAsync(stoppingToken))
                {
                    if (held is not null)
                    {
                        await held.DisposeAsync();
                        _logger.LogWarning("Telegram polling qulfi yo'qoldi (baza ulanishi uzildi).");
                    }

                    held = await TryAcquirePollingLockAsync(stoppingToken);
                    if (held is null)
                    {
                        await Task.Delay(LockRetryInterval, stoppingToken).ContinueWith(_ => { });
                        continue;
                    }

                    _logger.LogInformation("Telegram bot polling boshlandi.");
                    await SetMenuButtonAsync(http, stoppingToken);
                }

                await PollOnceAsync(http, stoppingToken);
            }
        }
        finally
        {
            if (held is not null) await held.DisposeAsync();
        }
    }

    private static readonly TimeSpan LockRetryInterval = TimeSpan.FromSeconds(60);
    private bool _lockBusyLogged;

    private async Task<IHeldLock?> TryAcquirePollingLockAsync(CancellationToken ct)
    {
        try
        {
            var held = await _lock.TryAcquireAsync("telegram-bot-polling", ct);
            if (held is null && !_lockBusyLogged)
            {
                _logger.LogInformation("Telegram polling boshqa API nusxasida ishlayapti - bu nusxa kutib turadi.");
                _lockBusyLogged = true;
            }
            return held;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Telegram polling qulfini olib bo'lmadi (baza ishlamayaptimi?).");
            return null;
        }
    }

    private async Task PollOnceAsync(HttpClient http, CancellationToken stoppingToken)
    {
        try
        {
            var url = $"https://api.telegram.org/bot{_botToken}/getUpdates?offset={_offset}&timeout=30";
            var response = await http.GetFromJsonAsync<TelegramUpdatesResponse>(url, stoppingToken);

            if (response?.Result is null || response.Result.Count == 0)
                return;

            foreach (var update in response.Result)
            {
                _offset = update.UpdateId + 1;
                await HandleUpdateAsync(http, update, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Ilova to'xtatilmoqda - kutilgan holat.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Telegram getUpdates so'rovida xatolik. 5 soniyadan keyin qayta urinamiz.");
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ContinueWith(_ => { });
        }
    }

    private async Task HandleUpdateAsync(HttpClient http, TelegramUpdate update, CancellationToken ct)
    {
        if (update.CallbackQuery is not null)
        {
            await HandleCallbackAsync(http, update.CallbackQuery, ct);
            return;
        }

        var message = update.Message;
        if (message?.Chat is null)
            return;

        var chatId = message.Chat.Id;

        if (message.Contact is not null)
        {
            // Faqat foydalanuvchining O'Z raqami qabul qilinadi. Telegram'da boshqa odamning
            // kontaktini ham yuborish mumkin - u holda contact.user_id yuboruvchining id'siga
            // teng bo'lmaydi (yoki umuman bo'lmaydi). Busiz begona odam istalgan raqamni
            // (masalan admin raqamini) o'z chatiga ulab, OTP orqali parolni tiklay olardi.
            if (message.From is null || message.Contact.UserId is null || message.Contact.UserId != message.From.Id)
            {
                _logger.LogWarning("Begona kontakt rad etildi (ChatId={ChatId}).", chatId);
                await SendMessageAsync(
                    http,
                    chatId,
                    "❌ Faqat o'zingizning telefon raqamingizni ulashingiz mumkin. Pastdagi \"📱 Telefon raqamni ulashish\" tugmasini bosing.",
                    ct);
                return;
            }

            await LinkPhoneAsync(http, chatId, message.Contact, message.From.Username, ct);
            return;
        }

        if (string.Equals(message.Text?.Trim(), "/start", StringComparison.OrdinalIgnoreCase))
        {
            // Mini App faqat hamshiralar uchun: raqami ulangan hamshiraga darhol uni ochish tugmasini beramiz.
            if (_miniAppUrl is not null && await IsNurseChatAsync(chatId, ct))
            {
                await SetChatMenuButtonAsync(http, chatId, true, ct);
                await SendOpenAppAsync(http, chatId, "👋 Xush kelibsiz! Hamshira panelini shu yerning o'zida ochishingiz mumkin.\n\n" + SoundHint, ct);
                return;
            }

            await SendRequestContactPromptAsync(http, chatId, ct);
        }
    }

    // Bot xabarlari ovozli yuboriladi, lekin foydalanuvchi chat ovozini o'chirgan bo'lsa, uni bot yoqa olmaydi
    // (Telegram API'da bunday imkon yo'q) - shuning uchun hamshiraga qanday yoqishni aytamiz.
    private const string SoundHint =
        "🔔 Yangi bronlar shu chatga ovozli xabar bo'lib keladi. Ovoz chiqmasa: tepadagi MedFlow nomini bosing va \"Звук\" (Ovoz) ni yoqing.";

    private static readonly UserRole[] NurseRoles = { UserRole.AdultNurse, UserRole.PediatricNurse };

    /// <summary>Bu chatga ulangan raqam hamshira hisobiga tegishlimi (Mini App faqat hamshiralar uchun).</summary>
    private async Task<bool> IsNurseChatAsync(long chatId, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var phone = await uow.TelegramLinks.Query().Where(l => l.ChatId == chatId).Select(l => l.PhoneNumber).FirstOrDefaultAsync(ct);
        if (phone is null) return false;

        var forms = PhoneNumberNormalizer.StorageForms(phone);
        return await uow.Users.Query().AnyAsync(u => forms.Contains(u.PhoneNumber) && NurseRoles.Contains(u.Role), ct);
    }

    /// <summary>
    /// Menyu tugmasi: hamma uchun odatiy menyu (bemorlarga Mini App ko'rinmaydi), raqami ulangan har bir
    /// hamshira chatida esa "MedFlow" tugmasi Mini App'ni ochadi. Manzil sozlanmagan bo'lsa hamshiralarda ham
    /// odatiy menyu qaytariladi (tunnel manzili o'zgarganda eski, ishlamaydigan havola qolib ketmasin).
    /// </summary>
    private async Task SetMenuButtonAsync(HttpClient http, CancellationToken ct)
    {
        await PostMenuButtonAsync(http, null, new { type = "default" }, ct);

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var nursePhones = await uow.Users.Query().Where(u => NurseRoles.Contains(u.Role)).Select(u => u.PhoneNumber).ToListAsync(ct);
            var normalized = nursePhones.Select(PhoneNumberNormalizer.Normalize).Where(p => p.Length > 0).Distinct().ToList();
            var chats = await uow.TelegramLinks.Query().Where(l => normalized.Contains(l.PhoneNumber)).Select(l => l.ChatId).ToListAsync(ct);

            foreach (var chatId in chats)
            {
                await SetChatMenuButtonAsync(http, chatId, true, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Hamshiralar chatiga Mini App tugmasini o'rnatib bo'lmadi.");
        }
    }

    /// <summary>Bitta chat uchun menyu tugmasi: hamshira bo'lsa (va manzil bor bo'lsa) Mini App, aks holda odatiy.</summary>
    private Task SetChatMenuButtonAsync(HttpClient http, long chatId, bool isNurse, CancellationToken ct)
    {
        object menuButton = isNurse && _miniAppUrl is not null
            ? new { type = "web_app", text = "MedFlow", web_app = new { url = _miniAppUrl } }
            : new { type = "default" };
        return PostMenuButtonAsync(http, chatId, menuButton, ct);
    }

    private async Task PostMenuButtonAsync(HttpClient http, long? chatId, object menuButton, CancellationToken ct)
    {
        try
        {
            object payload = chatId is null
                ? new { menu_button = menuButton }
                : new { chat_id = chatId.Value, menu_button = menuButton };
            var response = await http.PostAsJsonAsync($"https://api.telegram.org/bot{_botToken}/setChatMenuButton", payload, ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Telegram menyu tugmasini o'rnatib bo'lmadi: {Status}", (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Telegram menyu tugmasini o'rnatib bo'lmadi.");
        }
    }

    private async Task SendOpenAppAsync(HttpClient http, long chatId, string text, CancellationToken ct)
    {
        var payload = new
        {
            chat_id = chatId,
            text,
            reply_markup = new
            {
                inline_keyboard = new[]
                {
                    new[] { new { text = "🩺 MedFlow'ni ochish", web_app = new { url = _miniAppUrl } } }
                }
            }
        };

        await http.PostAsJsonAsync($"https://api.telegram.org/bot{_botToken}/sendMessage", payload, ct);
    }

    private async Task SendRequestContactPromptAsync(HttpClient http, long chatId, CancellationToken ct)
    {
        var payload = new
        {
            chat_id = chatId,
            text = "👋 MedFlow botiga xush kelibsiz!\n\nRo'yxatdan o'tish/kirish paytida telefon raqamingizni tasdiqlash uchun, pastdagi tugma orqali raqamingizni ulashing.",
            reply_markup = new
            {
                keyboard = new[]
                {
                    new[]
                    {
                        new { text = "📱 Telefon raqamni ulashish", request_contact = true }
                    }
                },
                resize_keyboard = true,
                one_time_keyboard = true
            }
        };

        await http.PostAsJsonAsync($"https://api.telegram.org/bot{_botToken}/sendMessage", payload, ct);
    }

    private async Task LinkPhoneAsync(HttpClient http, long chatId, TelegramContact contact, string? username, CancellationToken ct)
    {
        // Raqam kanonik "+998..." ko'rinishida saqlanadi - OTP/auth qidiruvi ham shu formatda.
        var phoneNumber = PhoneNumberNormalizer.Normalize(contact.PhoneNumber);
        if (phoneNumber.Length == 0)
        {
            await SendMessageAsync(http, chatId, "❌ Telefon raqamini aniqlab bo'lmadi. Iltimos, qaytadan urinib ko'ring.", ct);
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // PHONE_NUMBER va CHAT_ID bo'yicha alohida izlaymiz: bitta "OR" so'rovi ikkala
        // unique index'ga tegishli qatorlarni aralashtirib yuborardi (X-9).
        var byPhone = await uow.TelegramLinks.Query().FirstOrDefaultAsync(l => l.PhoneNumber == phoneNumber, ct);
        var byChat = await uow.TelegramLinks.Query().FirstOrDefaultAsync(l => l.ChatId == chatId, ct);

        TelegramLink? target;

        if (byPhone is not null && byChat is not null && byPhone.Id != byChat.Id)
        {
            // Konflikt: bu chat boshqa raqamga, bu raqam esa boshqa chatga bog'langan.
            // Yangi kontakt ustuvor: eski chat bog'lanishini o'chirib, CHAT_ID slotini
            // alohida saqlashda bo'shatamiz (delete va update tartibi deterministik bo'lsin).
            uow.TelegramLinks.Remove(byChat);
            await uow.SaveChangesAsync(ct);

            target = byPhone;
        }
        else
        {
            target = byPhone ?? byChat;
        }

        if (target is not null)
        {
            target.PhoneNumber = phoneNumber;
            target.ChatId = chatId;
            target.TelegramUsername = username;
            target.LinkedAt = DateTimeOffset.UtcNow;
            uow.TelegramLinks.Update(target);
        }
        else
        {
            await uow.TelegramLinks.AddAsync(new TelegramLink
            {
                PhoneNumber = phoneNumber,
                ChatId = chatId,
                TelegramUsername = username,
                LinkedAt = DateTimeOffset.UtcNow
            }, ct);
        }

        try
        {
            await uow.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Masalan, parallel yangilanish sababli unique index to'qnashuvi: polling
            // sikli qulab tushmasligi uchun xatoni ushlaymiz va foydalanuvchiga aytamiz.
            _logger.LogWarning(ex, "Telegram bog'lanishini saqlashda konflikt (ChatId={ChatId}).", chatId);
            await SendMessageAsync(http, chatId, "❌ Bu chat allaqachon boshqa raqamga bog'langan. Iltimos, administratorga murojaat qiling.", ct);
            return;
        }

        await SendMessageAsync(
            http,
            chatId,
            $"✅ Raqamingiz ({phoneNumber}) ulandi! Endi MedFlow'da ro'yxatdan o'tish/kirish paytida tasdiqlash kodini shu chatga yuboramiz.",
            ct,
            removeKeyboard: true);

        // Mini App faqat hamshiralarga: bemor chatida menyu odatiy holga qaytadi
        var isNurse = await IsNurseChatAsync(chatId, ct);
        await SetChatMenuButtonAsync(http, chatId, isNurse, ct);
        if (isNurse && _miniAppUrl is not null)
        {
            await SendOpenAppAsync(http, chatId, "Hamshira panelini Telegram ichida ochish uchun pastdagi tugmani bosing.\n\n" + SoundHint, ct);
        }
    }

    /// <summary>
    /// Inline tugma bosildi: baho ("fb:{b|c}:{id}:{score}"), seansni ko'chirish ("rs:{id}"),
    /// bronni bekor qilish ("bc:{id}" -> tasdiq "bcy:{id}" / "bcn:{id}").
    /// </summary>
    private async Task HandleCallbackAsync(HttpClient http, TelegramCallbackQuery callback, CancellationToken ct)
    {
        var chatId = callback.Message?.Chat?.Id;
        var messageId = callback.Message?.MessageId;
        var original = callback.Message?.Text ?? string.Empty;
        var parts = callback.Data?.Split(':') ?? Array.Empty<string>();
        string answer;
        object? keepButtons = null;

        try
        {
            if (chatId is null || parts.Length < 2 || !long.TryParse(parts[parts[0] == FeedbackButtons.Prefix ? 2 : 1], out var id))
            {
                answer = "Noma'lum so'rov.";
            }
            else
            {
                using var scope = _scopeFactory.CreateScope();
                var sp = scope.ServiceProvider;

                switch (parts[0])
                {
                    case FeedbackButtons.Prefix when parts.Length == 4 && int.TryParse(parts[3], out var score):
                        answer = await sp.GetRequiredService<IFeedbackService>()
                            .SubmitFromTelegramAsync(parts[1], id, score, chatId.Value, ct);
                        break;

                    case TelegramActions.PostponeSession:
                        answer = await sp.GetRequiredService<ISessionService>()
                            .PostponeFromTelegramAsync(id, chatId.Value, ct);
                        break;

                    case TelegramActions.CancelBooking:
                        // Tasodifiy bosilmasin - tasdiq so'raymiz
                        answer = "Bronni rostdan ham bekor qilasizmi?";
                        keepButtons = new
                        {
                            inline_keyboard = new[]
                            {
                                new[]
                                {
                                    new { text = "✅ Ha, bekor qilish", callback_data = $"{TelegramActions.CancelBookingYes}:{id}" },
                                    new { text = "↩️ Yo'q", callback_data = $"{TelegramActions.CancelBookingNo}:{id}" }
                                }
                            }
                        };
                        break;

                    case TelegramActions.CancelBookingYes:
                        answer = await sp.GetRequiredService<IBookingService>()
                            .PatientCancelFromTelegramAsync(id, chatId.Value, ct);
                        break;

                    case TelegramActions.NurseAcceptBooking:
                        answer = await sp.GetRequiredService<IBookingService>()
                            .NurseConfirmFromTelegramAsync(id, chatId.Value, ct);
                        break;

                    case TelegramActions.CancelBookingNo:
                        answer = "Bron saqlab qolindi.";
                        break;

                    default:
                        answer = "Noma'lum so'rov.";
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Telegram tugmasi ishlamadi (data={Data}).", callback.Data);
            answer = "Xatolik yuz berdi, keyinroq urinib ko'ring.";
        }

        // Tugma "aylanib" turmasligi uchun javob
        await http.PostAsJsonAsync($"https://api.telegram.org/bot{_botToken}/answerCallbackQuery",
            new { callback_query_id = callback.Id, text = answer.Split('\n')[0] }, ct);

        if (chatId is null || messageId is null) return;

        // Asl xabar matni saqlanadi (oldingi javob qatori bo'lsa - almashtiriladi), tugmalar olib tashlanadi
        var baseText = original.Split("\n\n— ")[0];
        var text = $"{baseText}\n\n— {answer}";
        object payload = keepButtons is null
            ? new { chat_id = chatId.Value, message_id = messageId.Value, text }
            : new { chat_id = chatId.Value, message_id = messageId.Value, text, reply_markup = keepButtons };
        await http.PostAsJsonAsync($"https://api.telegram.org/bot{_botToken}/editMessageText", payload, ct);
    }

    private async Task SendMessageAsync(HttpClient http, long chatId, string text, CancellationToken ct, bool removeKeyboard = false)
    {
        var payload = new
        {
            chat_id = chatId,
            text,
            reply_markup = removeKeyboard ? new { remove_keyboard = true } : null
        };

        await http.PostAsJsonAsync($"https://api.telegram.org/bot{_botToken}/sendMessage", payload, ct);
    }

    private sealed class TelegramUpdatesResponse
    {
        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("result")]
        public List<TelegramUpdate>? Result { get; set; }
    }

    private sealed class TelegramUpdate
    {
        [JsonPropertyName("update_id")]
        public long UpdateId { get; set; }

        [JsonPropertyName("message")]
        public TelegramMessage? Message { get; set; }

        [JsonPropertyName("callback_query")]
        public TelegramCallbackQuery? CallbackQuery { get; set; }
    }

    private sealed class TelegramCallbackQuery
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = null!;

        [JsonPropertyName("from")]
        public TelegramUser? From { get; set; }

        [JsonPropertyName("message")]
        public TelegramMessage? Message { get; set; }

        [JsonPropertyName("data")]
        public string? Data { get; set; }
    }

    private sealed class TelegramMessage
    {
        [JsonPropertyName("message_id")]
        public long MessageId { get; set; }

        [JsonPropertyName("chat")]
        public TelegramChat? Chat { get; set; }

        [JsonPropertyName("from")]
        public TelegramUser? From { get; set; }

        [JsonPropertyName("text")]
        public string? Text { get; set; }

        [JsonPropertyName("contact")]
        public TelegramContact? Contact { get; set; }
    }

    private sealed class TelegramChat
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }
    }

    private sealed class TelegramUser
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("username")]
        public string? Username { get; set; }
    }

    private sealed class TelegramContact
    {
        [JsonPropertyName("phone_number")]
        public string PhoneNumber { get; set; } = null!;

        /// <summary>Kontakt egasining Telegram id'si; begona (telefon kitobidan) kontaktda bo'lmasligi mumkin.</summary>
        [JsonPropertyName("user_id")]
        public long? UserId { get; set; }
    }
}

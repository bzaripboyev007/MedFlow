using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MedFlow.Application.Common;

/// <summary>Telegram sozlamalari ("Telegram" bo'limi): bot tokeni va Mini App manzili.</summary>
public class TelegramOptions
{
    public const string SectionName = "Telegram";

    public string? BotToken { get; set; }

    /// <summary>Mini App ochiladigan ommaviy HTTPS manzil (masalan https://xxx.trycloudflare.com/tg). Bo'sh bo'lsa tugma chiqmaydi.</summary>
    public string? MiniAppUrl { get; set; }
}

/// <summary>
/// Telegram Mini App bergan initData ni tekshiradi (https://core.telegram.org/bots/webapps#validating-data-received-via-the-mini-app).
/// Imzo bot tokeni bilan hisoblanadi: tokenni bilmagan odam initData ni soxtalashtira olmaydi.
/// </summary>
public static class TelegramInitData
{
    /// <summary>initData shuncha vaqtdan eski bo'lsa rad etiladi (o'g'irlangan satrni keyin qayta ishlatib bo'lmasin).</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);

    /// <summary>Imzo to'g'ri va yangi bo'lsa Telegram foydalanuvchi id sini qaytaradi, aks holda null.</summary>
    public static long? Validate(string? initData, string? botToken, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(initData) || string.IsNullOrWhiteSpace(botToken) || initData.Length > 4096)
        {
            return null;
        }

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in initData.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0) return null;
            var key = Uri.UnescapeDataString(part[..eq]);
            // "+" bo'sh joy degani (URLSearchParams kabi); %2B esa haqiqiy "+" - shuning uchun avval almashtiramiz.
            var value = Uri.UnescapeDataString(part[(eq + 1)..].Replace('+', ' '));
            if (!fields.TryAdd(key, value)) return null; // takroriy kalit - shubhali
        }

        if (!fields.Remove("hash", out var hash) || hash.Length != 64)
        {
            return null;
        }

        var dataCheckString = string.Join('\n', fields.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"{f.Key}={f.Value}"));
        var secretKey = HMACSHA256.HashData(Encoding.UTF8.GetBytes("WebAppData"), Encoding.UTF8.GetBytes(botToken));
        var expected = HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString));

        byte[] provided;
        try
        {
            provided = Convert.FromHexString(hash);
        }
        catch (FormatException)
        {
            return null;
        }

        if (!CryptographicOperations.FixedTimeEquals(expected, provided))
        {
            return null;
        }

        if (!fields.TryGetValue("auth_date", out var authDateRaw) || !long.TryParse(authDateRaw, out var authDateUnix))
        {
            return null;
        }

        var age = now - DateTimeOffset.FromUnixTimeSeconds(authDateUnix);
        if (age > MaxAge || age < TimeSpan.FromMinutes(-5))
        {
            return null;
        }

        if (!fields.TryGetValue("user", out var userJson))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(userJson);
            return doc.RootElement.TryGetProperty("id", out var id) && id.TryGetInt64(out var userId) ? userId : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Testlar uchun: berilgan maydonlarni Telegram kabi imzolab, initData satrini yasaydi.</summary>
    public static string Sign(IReadOnlyDictionary<string, string> fields, string botToken)
    {
        var dataCheckString = string.Join('\n', fields.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"{f.Key}={f.Value}"));
        var secretKey = HMACSHA256.HashData(Encoding.UTF8.GetBytes("WebAppData"), Encoding.UTF8.GetBytes(botToken));
        var hash = Convert.ToHexString(HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString))).ToLowerInvariant();
        return string.Join('&', fields.Select(f => $"{Uri.EscapeDataString(f.Key)}={Uri.EscapeDataString(f.Value)}")) + "&hash=" + hash;
    }
}

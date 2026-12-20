namespace MedFlow.Application.Common;

/// <summary>
/// Retsept fayli uchun qoidalar: faqat rasm (jpg, png) yoki PDF, hajmi cheklangan.
/// Fayl turi klient yuborgan Content-Type'ga emas, kengaytma va faylning birinchi baytlariga
/// qarab aniqlanadi - aks holda HTML/SVG kabi faylni "rasm" deb yuklab qo'yish mumkin edi.
/// </summary>
public static class PrescriptionFileRules
{
    public const long MaxFileSizeBytes = 10 * 1024 * 1024;

    private static readonly Dictionary<string, (string ContentType, byte[][] Signatures)> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = ("image/jpeg", new[] { new byte[] { 0xFF, 0xD8, 0xFF } }),
        [".jpeg"] = ("image/jpeg", new[] { new byte[] { 0xFF, 0xD8, 0xFF } }),
        [".png"] = ("image/png", new[] { new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A } }),
        [".pdf"] = ("application/pdf", new[] { new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D } })
    };

    public const string AllowedListText = "jpg, jpeg, png, pdf";

    /// <summary>
    /// Faylni tekshiradi. Muvaffaqiyatda xavfsiz Content-Type qaytaradi, aks holda xato matnini.
    /// Oqim (stream) boshiga qaytariladi.
    /// </summary>
    public static bool TryValidate(Stream content, string fileName, out string contentType, out string? error)
    {
        contentType = string.Empty;
        error = null;

        if (content.Length == 0)
        {
            error = "Fayl bo'sh.";
            return false;
        }

        if (content.Length > MaxFileSizeBytes)
        {
            error = $"Fayl hajmi {MaxFileSizeBytes / (1024 * 1024)} MB dan oshmasligi kerak.";
            return false;
        }

        var extension = Path.GetExtension(fileName ?? string.Empty);
        if (!Allowed.TryGetValue(extension, out var rule))
        {
            error = $"Faqat quyidagi fayl turlari qabul qilinadi: {AllowedListText}.";
            return false;
        }

        if (!content.CanSeek)
        {
            error = "Faylni o'qib bo'lmadi.";
            return false;
        }

        var header = new byte[8];
        content.Position = 0;
        var read = content.Read(header, 0, header.Length);
        content.Position = 0;

        var matches = rule.Signatures.Any(sig => read >= sig.Length && header.AsSpan(0, sig.Length).SequenceEqual(sig));
        if (!matches)
        {
            error = "Fayl mazmuni uning turiga mos kelmaydi.";
            return false;
        }

        contentType = rule.ContentType;
        return true;
    }

    /// <summary>
    /// Onlayn bron formasidan kelgan retsept rasmini tekshiradi: faqat "data:image/jpeg|png;base64,..."
    /// ko'rinishi, hajmi chegarada va baytlari haqiqatan jpg/png bo'lsa qabul qilinadi.
    /// </summary>
    public static bool TryValidateImageDataUrl(string value, out string? error)
    {
        error = null;
        var trimmed = value.Trim();

        string extension;
        if (trimmed.StartsWith("data:image/jpeg;base64,", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("data:image/jpg;base64,", StringComparison.OrdinalIgnoreCase))
        {
            extension = ".jpg";
        }
        else if (trimmed.StartsWith("data:image/png;base64,", StringComparison.OrdinalIgnoreCase))
        {
            extension = ".png";
        }
        else
        {
            error = "Retsept faqat jpg yoki png rasm ko'rinishida yuklanadi.";
            return false;
        }

        var base64 = trimmed[(trimmed.IndexOf(',') + 1)..];
        // base64 asl hajmdan ~4/3 marta katta.
        if (base64.Length > MaxFileSizeBytes / 3 * 4 + 4)
        {
            error = $"Fayl hajmi {MaxFileSizeBytes / (1024 * 1024)} MB dan oshmasligi kerak.";
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            error = "Retsept rasmi buzilgan.";
            return false;
        }

        using var stream = new MemoryStream(bytes);
        return TryValidate(stream, "file" + extension, out _, out error);
    }

    /// <summary>
    /// Bazadagi qiymatdan fayl kalitini ajratadi. Eski yozuvlarda to'liq ochiq URL
    /// ("http://host:9000/bucket/abc.jpg") saqlangan, yangilarida faqat kalit ("abc.jpg").
    /// </summary>
    public static string ToStorageKey(string storedValue)
    {
        if (string.IsNullOrWhiteSpace(storedValue))
        {
            return string.Empty;
        }

        var trimmed = storedValue.Trim();
        var queryIndex = trimmed.IndexOfAny(new[] { '?', '#' });
        if (queryIndex >= 0)
        {
            trimmed = trimmed[..queryIndex];
        }

        var slashIndex = trimmed.LastIndexOf('/');
        return slashIndex >= 0 ? trimmed[(slashIndex + 1)..] : trimmed;
    }
}

using System.Text.RegularExpressions;

namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>Bron retsepti: fayl kalitini tanish va eski Base64 yozuvlarni o'qish.</summary>
public static partial class BookingPrescription
{
    // Fayl xotirasi kaliti: 32 ta hex (Guid "N") + ruxsat etilgan kengaytma. Eski yozuvlarda bu ustunda
    // asl fayl nomi ("retsept.jpg") turardi - ular kalit hisoblanmaydi.
    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|jpeg|png|pdf)$", RegexOptions.IgnoreCase)]
    private static partial Regex StorageKeyRegex();

    public static bool IsStorageKey(string? value) =>
        !string.IsNullOrWhiteSpace(value) && StorageKeyRegex().IsMatch(value);

    /// <summary>"data:image/png;base64,...." ko'rinishidagi matndan baytlar va kengaytmani ajratadi.</summary>
    public static bool TryDecodeDataUrl(string? dataUrl, out byte[] bytes, out string extension)
    {
        bytes = Array.Empty<byte>();
        extension = string.Empty;

        if (string.IsNullOrWhiteSpace(dataUrl) || !dataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var comma = dataUrl.IndexOf(',');
        if (comma < 0)
        {
            return false;
        }

        var header = dataUrl[5..comma].ToLowerInvariant(); // "image/png;base64"
        if (!header.EndsWith(";base64"))
        {
            return false;
        }

        extension = header[..^";base64".Length] switch
        {
            "image/jpeg" or "image/jpg" => ".jpg",
            "image/png" => ".png",
            "application/pdf" => ".pdf",
            _ => string.Empty
        };
        if (extension.Length == 0)
        {
            return false;
        }

        try
        {
            bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
            return bytes.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

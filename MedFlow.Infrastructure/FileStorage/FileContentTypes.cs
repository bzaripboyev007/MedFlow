namespace MedFlow.Infrastructure.FileStorage;

/// <summary>Saqlangan fayl turini kalitdagi kengaytmadan aniqlash (yuklashda mazmun allaqachon tekshirilgan).</summary>
internal static class FileContentTypes
{
    public static string FromKey(string storageKey) =>
        Path.GetExtension(storageKey).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream"
        };
}

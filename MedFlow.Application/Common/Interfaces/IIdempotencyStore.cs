namespace MedFlow.Application.Common.Interfaces;

/// <summary>Idempotency-Key yozuvlari (ADM.IDEMPOTENCY_KEYS).</summary>
public interface IIdempotencyStore
{
    /// <summary>Kalitni "bajarilmoqda" deb egallaydi. Kalit allaqachon bor bo'lsa false.</summary>
    Task<bool> TryBeginAsync(string keyHash, string requestHash, CancellationToken ct = default);

    Task<IdempotencyEntry?> GetAsync(string keyHash, CancellationToken ct = default);

    /// <summary>Muvaffaqiyatli javobni saqlaydi - takroriy so'rovga aynan shu qaytariladi.</summary>
    Task CompleteAsync(string keyHash, int statusCode, string responseBody, CancellationToken ct = default);

    /// <summary>So'rov muvaffaqiyatsiz tugadi: kalit bo'shatiladi, mijoz tuzatib qayta yubora oladi.</summary>
    Task ForgetAsync(string keyHash, CancellationToken ct = default);

    Task<int> DeleteOlderThanAsync(DateTimeOffset olderThan, CancellationToken ct = default);
}

public sealed record IdempotencyEntry(string RequestHash, int? StatusCode, string? ResponseBody);

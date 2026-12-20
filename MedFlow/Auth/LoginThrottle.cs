using MedFlow.Application.Common;
using Microsoft.Extensions.Caching.Memory;

namespace MedFlow.Auth;

/// <summary>
/// Login urinishlarini (telefon raqami + IP) juftligi bo'yicha cheklaydi. Ilgari hisob 5 ta xato urinishdan
/// keyin butunlay bloklanardi va raqamni bilgan har kim istalgan hisobni (admin ham) cheksiz bloklab qo'ya olardi.
/// Endi qattiq chegara faqat shu IP uchun ishlaydi; hisob darajasidagi umumiy chegara (AuthService) ancha yuqori.
/// </summary>
public class LoginThrottle
{
    private const int MaxFailures = 5;
    private static readonly TimeSpan BlockDuration = TimeSpan.FromMinutes(AuthConstants.LockoutMinutes);

    private readonly IMemoryCache _cache;

    public LoginThrottle(IMemoryCache cache)
    {
        _cache = cache;
    }

    public static string Key(string? phoneNumber, string? ip)
        => $"login:{PhoneNumberNormalizer.Normalize(phoneNumber)}:{ip ?? "unknown"}";

    public bool IsBlocked(string key, out int minutesLeft)
    {
        minutesLeft = 0;
        if (_cache.TryGetValue<Entry>(key, out var entry) && entry is { BlockedUntil: { } until } && until > DateTimeOffset.UtcNow)
        {
            minutesLeft = (int)Math.Ceiling((until - DateTimeOffset.UtcNow).TotalMinutes);
            return true;
        }

        return false;
    }

    public void RegisterFailure(string key)
    {
        lock (_cache)
        {
            var entry = _cache.TryGetValue<Entry>(key, out var existing) && existing is not null ? existing : new Entry();
            entry.Failures++;
            if (entry.Failures >= MaxFailures)
            {
                entry.BlockedUntil = DateTimeOffset.UtcNow.Add(BlockDuration);
                entry.Failures = 0;
            }

            _cache.Set(key, entry, BlockDuration);
        }
    }

    public void Reset(string key) => _cache.Remove(key);

    private sealed class Entry
    {
        public int Failures { get; set; }
        public DateTimeOffset? BlockedUntil { get; set; }
    }
}

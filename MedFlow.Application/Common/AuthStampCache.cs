using System.Collections.Concurrent;

namespace MedFlow.Application.Common;

/// <summary>
/// JWT tekshiruvi (SecurityStamp + hamshira faolligi) natijasining qisqa muddatli keshi: ilgari har bir
/// himoyalangan so'rovda bazaga alohida so'rov ketardi. Parol almashsa, sessiyalar yopilsa yoki hamshira
/// faolsizlantirilsa kesh darhol tozalanadi (AuthCacheInvalidationInterceptor - saqlash muvaffaqiyatli
/// bo'lgandan keyin), shuning uchun eski token kesh tufayli "tirik" qolmaydi.
/// Bitta server jarayoni uchun mo'ljallangan (ikkinchi nusxa ishlatilsa - TTL ichida kechikish bo'lishi mumkin).
/// </summary>
public static class AuthStampCache
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    private static readonly ConcurrentDictionary<long, (string? Stamp, bool NurseActive, DateTime ExpiresUtc)> Entries = new();

    public static bool TryGet(long userId, out string? stamp, out bool nurseActive)
    {
        if (Entries.TryGetValue(userId, out var entry) && entry.ExpiresUtc > DateTime.UtcNow)
        {
            stamp = entry.Stamp;
            nurseActive = entry.NurseActive;
            return true;
        }

        stamp = null;
        nurseActive = false;
        return false;
    }

    public static void Set(long userId, string? stamp, bool nurseActive)
    {
        // Juda ko'p yozuv yig'ilib qolmasin (eskirganlari vaqti-vaqti bilan tozalanadi)
        if (Entries.Count > 10_000)
        {
            var now = DateTime.UtcNow;
            foreach (var pair in Entries)
            {
                if (pair.Value.ExpiresUtc <= now) Entries.TryRemove(pair.Key, out _);
            }
        }

        Entries[userId] = (stamp, nurseActive, DateTime.UtcNow.Add(Ttl));
    }

    public static void Invalidate(long userId) => Entries.TryRemove(userId, out _);

    public static void Clear() => Entries.Clear();
}

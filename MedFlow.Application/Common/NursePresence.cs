using System.Collections.Concurrent;

namespace MedFlow.Application.Common;

/// <summary>
/// Hamshira hozir ilovada ("Onlayn")mi: uning oxirgi so'rovi vaqti xotirada saqlanadi.
/// Hamshira paneli ochiq turganda har 10 soniyada so'rov yuboradi, shuning uchun 2 daqiqa jimlik - chiqib ketgan degani.
/// Bazaga yozilmaydi: server qayta ishga tushsa, birinchi so'rovdayoq o'zi tiklanadi.
/// </summary>
public static class NursePresence
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    private static readonly ConcurrentDictionary<int, DateTime> LastSeenUtc = new();

    public static void Touch(int nurseId) => LastSeenUtc[nurseId] = DateTime.UtcNow;

    public static bool IsOnline(int nurseId) => IsOnline(nurseId, DateTime.UtcNow);

    public static bool IsOnline(int nurseId, DateTime nowUtc) =>
        LastSeenUtc.TryGetValue(nurseId, out var seen) && nowUtc - seen <= Window;
}

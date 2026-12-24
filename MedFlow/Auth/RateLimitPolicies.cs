using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace MedFlow.Auth;

/// <summary>
/// Ochiq (anonim) endpoint'lar uchun IP bo'yicha so'rovlar chegarasi: anonim bron formasini spam bilan
/// to'ldirish va OTP/login'ni ketma-ket urinishlar bilan "bombardimon" qilishning oldini oladi.
/// Chegaradan oshganda 429 Too Many Requests qaytadi.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>AuthController: login, ro'yxatdan o'tish, OTP yuborish/tekshirish, parol tiklash.</summary>
    public const string Auth = "auth";

    /// <summary>Anonim onlayn bron yaratish.</summary>
    public const string PublicBooking = "public-booking";

    /// <summary>Anonim bron retsepti yuklash (fayl qayta tanlansa ham yetarli, lekin disk to'ldirilmasin).</summary>
    public const string PublicUpload = "public-upload";
    /// <summary>Retsept fayli yuklash: foydalanuvchi bo'yicha (saqlash joyini to'ldirib yuborishning oldini oladi).</summary>
    public const string FileUpload = "file-upload";

    /// <summary>Anonim o'qish endpoint'lari (hamshiralar ro'yxati, kun ma'lumoti, narxlar): bazani so'rovlar bilan band qilmaslik.</summary>
    public const string PublicRead = "public-read";

    /// <summary>Dori savol-javobi: har so'rov modelni band qiladi (pullik modelda - pul sarflaydi).</summary>
    public const string MedicineQa = "medicine-qa";

    public static IServiceCollection AddMedFlowRateLimiting(this IServiceCollection services)
    {
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Chegaralar bitta IP ortida (klinika Wi-Fi, bitta provayder NAT) ~10 kishi bir vaqtda ishlashiga
            // mo'ljallangan. Parol terish hujumiga asosiy himoya - LoginThrottle (IP + raqam) va hisob blokirovkasi.
            options.AddPolicy(Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 100, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

            // Kirgan bemor - o'z hisobi bo'yicha (bitta Wi-Fi'dagi boshqalar unga xalal bermaydi), mehmon - IP bo'yicha.
            // Bitta raqamga ochiq bronlar soni servisda alohida cheklangan (MaxOpenBookingsPerPhone).
            options.AddPolicy(PublicBooking, context => UserOrIpLimiter(context, perUser: 5, perIp: 30, TimeSpan.FromMinutes(10)));
            options.AddPolicy(PublicUpload, context => UserOrIpLimiter(context, perUser: 10, perIp: 40, TimeSpan.FromMinutes(10)));
            options.AddPolicy(FileUpload, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));

            options.AddPolicy(MedicineQa, context => UserOrIpLimiter(context, perUser: 20, perIp: 20, TimeSpan.FromMinutes(1)));

            // Bron formasi kun/hamshira almashganda bir nechta so'rov yuboradi - oddiy foydalanish uchun yetarli.
            options.AddPolicy(PublicRead, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
    }

    private static RateLimitPartition<string> UserOrIpLimiter(HttpContext context, int perUser, int perIp, TimeSpan window)
    {
        var userId = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return userId is not null
            ? RateLimitPartition.GetFixedWindowLimiter("user:" + userId,
                _ => new FixedWindowRateLimiterOptions { PermitLimit = perUser, Window = window, QueueLimit = 0 })
            : RateLimitPartition.GetFixedWindowLimiter("ip:" + ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = perIp, Window = window, QueueLimit = 0 });
    }

    private static string ClientKey(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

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

    public static IServiceCollection AddMedFlowRateLimiting(this IServiceCollection services)
    {
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

            options.AddPolicy(PublicBooking, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));

            options.AddPolicy(PublicUpload, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
            options.AddPolicy(FileUpload, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));

            // Bron formasi kun/hamshira almashganda bir nechta so'rov yuboradi - oddiy foydalanish uchun yetarli.
            options.AddPolicy(PublicRead, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
    }

    private static string ClientKey(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

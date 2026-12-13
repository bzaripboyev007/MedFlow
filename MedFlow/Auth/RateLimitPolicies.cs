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
        });
    }

    private static string ClientKey(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

using System.Security.Claims;
using Serilog.Context;

namespace MedFlow.Middleware;

/// <summary>
/// Har so'rovga bitta "CorrelationId": mijoz X-Correlation-ID yuborsa (va u xavfsiz bo'lsa) o'sha,
/// aks holda ASP.NET TraceIdentifier. Javob sarlavhasiga qaytariladi va shu so'rovdagi barcha loglarga qo'shiladi -
/// foydalanuvchi xato haqida xabar bersa, shu ID bo'yicha loglardan topiladi.
/// </summary>
public class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";
    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();
        var correlationId = IsSafe(incoming) ? incoming : context.TraceIdentifier;
        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await _next(context);
        }
    }

    /// <summary>Autentifikatsiyadan keyin: loglarga UserId qo'shiladi (ism, telefon, token emas).</summary>
    public static async Task PushUserIdAsync(HttpContext context, Func<Task> next)
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        using (LogContext.PushProperty("UserId", userId))
        {
            await next();
        }
    }

    // Logga begona matn (qator ko'chirish, juda uzun qiymat) kiritib bo'lmasin
    private static bool IsSafe(string value)
        => value.Length is > 0 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':');
}

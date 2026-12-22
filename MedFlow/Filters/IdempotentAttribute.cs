using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedFlow.Application.Common.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;

namespace MedFlow.Filters;

/// <summary>
/// "Idempotency-Key" sarlavhasini qo'llab-quvvatlash (pul yoki bron yaratadigan POST'lar uchun).
/// - Sarlavha yo'q: oddiy so'rov (eski mijozlar buzilmaydi).
/// - Kalit yangi: amal bajariladi, 2xx javob saqlanadi.
/// - Xuddi shu kalit va shu ma'lumot: amal qayta bajarilmaydi, saqlangan javob qaytadi ("Idempotency-Replayed: true").
/// - Kalit boshqa ma'lumot bilan: 422. Birinchi so'rov hali tugamagan: 409.
/// - Amal xato bilan tugasa (4xx/5xx) kalit bo'shatiladi - mijoz tuzatib, shu kalit bilan qayta yuborishi mumkin.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotentAttribute : Attribute, IAsyncActionFilter
{
    public const string HeaderName = "Idempotency-Key";
    private const int MaxKeyLength = 100;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var key = http.Request.Headers[HeaderName].ToString();
        if (string.IsNullOrEmpty(key))
        {
            await next();
            return;
        }

        if (key.Length > MaxKeyLength)
        {
            context.Result = Problem(400, $"{HeaderName} {MaxKeyLength} belgidan oshmasligi kerak.");
            return;
        }

        var services = http.RequestServices;
        var store = services.GetRequiredService<IIdempotencyStore>();
        var json = services.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
        var ct = http.RequestAborted;

        var user = http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anon";
        var keyHash = Sha256($"{user}\n{http.Request.Method} {http.Request.Path}\n{key}");
        var requestHash = Sha256(JsonSerializer.Serialize(context.ActionArguments.Where(a => a.Value is not CancellationToken)
            .ToDictionary(a => a.Key, a => a.Value), json));

        if (!await store.TryBeginAsync(keyHash, requestHash, ct))
        {
            var existing = await store.GetAsync(keyHash, ct);
            context.Result = existing switch
            {
                null => Problem(409, "So'rov hozir bajarilmoqda. Birozdan keyin qayta urinib ko'ring."),
                { RequestHash: var h } when h != requestHash
                    => Problem(422, $"Bu {HeaderName} boshqa ma'lumot bilan ishlatilgan. Yangi so'rov uchun yangi kalit yuboring."),
                { StatusCode: null } => Problem(409, "Xuddi shu so'rov hozir bajarilmoqda. Birozdan keyin natijani tekshiring."),
                _ => Replay(http, existing),
            };
            return;
        }

        ActionExecutedContext executed;
        try
        {
            executed = await next();
        }
        catch
        {
            await store.ForgetAsync(keyHash, CancellationToken.None);
            throw;
        }

        var status = executed.Result switch
        {
            ObjectResult o => o.StatusCode ?? 200,
            IStatusCodeActionResult s => s.StatusCode ?? 200,
            _ => 500,
        };

        if (executed.Exception is null && status is >= 200 and < 300)
        {
            var body = executed.Result is ObjectResult { Value: { } value } ? JsonSerializer.Serialize(value, value.GetType(), json) : "";
            await store.CompleteAsync(keyHash, status, body, CancellationToken.None);
        }
        else
        {
            await store.ForgetAsync(keyHash, CancellationToken.None);
        }
    }

    private static IActionResult Replay(HttpContext http, IdempotencyEntry entry)
    {
        http.Response.Headers["Idempotency-Replayed"] = "true";
        return new ContentResult
        {
            StatusCode = entry.StatusCode,
            Content = entry.ResponseBody,
            ContentType = string.IsNullOrEmpty(entry.ResponseBody) ? null : "application/json; charset=utf-8",
        };
    }

    // Loyihadagi boshqa xatolar bilan bir xil shakl: { errors: { "": ["matn"] } }
    private static IActionResult Problem(int status, string message)
        => new ObjectResult(new { errors = new Dictionary<string, string[]> { [""] = new[] { message } } }) { StatusCode = status };

    private static string Sha256(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}

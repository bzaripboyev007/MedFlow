using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MedFlow.Health;

/// <summary>
/// /health/live  - jarayon tirikmi (hech narsaga ulanmaydi; Docker HEALTHCHECK va liveness probe).
/// /health/ready - so'rov qabul qilishga tayyormi: PostgreSQL ulanishi (readiness probe).
/// MinIO readiness'ga ataylab kiritilmagan: u o'chsa faqat retsept yuklash ishlamaydi, qolgan hammasi ishlaydi.
/// Javobda faqat holat bor - connection string, xato matni yoki ichki ma'lumot chiqmaydi.
/// </summary>
public static class HealthEndpoints
{
    private const string ReadyTag = "ready";

    public static IServiceCollection AddMedFlowHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: new[] { ReadyTag });
        return services;
    }

    public static void MapMedFlowHealthChecks(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteAsync })
            .AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag), ResponseWriter = WriteAsync })
            .AllowAnonymous();
    }

    private static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString()),
        });
    }
}

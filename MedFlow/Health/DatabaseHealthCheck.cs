using MedFlow.DataLayer.Repository.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MedFlow.Health;

/// <summary>/health/ready uchun: PostgreSQL'ga ulanib bo'ladimi. Xato matni javobga chiqmaydi (faqat logga).</summary>
public class DatabaseHealthCheck : IHealthCheck
{
    private readonly MedFlowDbContext _db;
    private readonly ILogger<DatabaseHealthCheck> _logger;

    public DatabaseHealthCheck(MedFlowDbContext db, ILogger<DatabaseHealthCheck> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Health: bazaga ulanib bo'lmadi");
            return HealthCheckResult.Unhealthy();
        }
    }
}

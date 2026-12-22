using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.BackgroundServices;

/// <summary>
/// Soatiga bir marta tozalash ishlari:
/// 1) bron formasi orqali yuklangan, lekin 24 soat ichida bronga biriktirilmagan retsept fayllari o'chiriladi;
/// 2) kuniga bir marta - "Audit:RetentionDays" (standart 365) kundan eski audit yozuvlari o'chiriladi
///    (ularda ism, telefon, allergiya bor va jadval cheksiz o'smasin).
/// </summary>
public class MaintenanceBackgroundService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan PendingUploadLifetime = TimeSpan.FromHours(24);
    private const int BatchSize = 200;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MaintenanceBackgroundService> _logger;
    private readonly int _auditRetentionDays;

    public MaintenanceBackgroundService(IServiceScopeFactory scopeFactory, ILogger<MaintenanceBackgroundService> logger, IConfiguration configuration)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _auditRetentionDays = Math.Max(30, configuration.GetValue("Audit:RetentionDays", 365));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanPendingUploadsAsync(stoppingToken);
                await CleanAuditLogsAsync(stoppingToken);
                await CleanIdempotencyKeysAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "MaintenanceBackgroundService xatolikka uchradi.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // shutdown
            }
        }
    }

    // Idempotency-Key javoblari 24 soat saqlanadi: mijoz shu vaqt ichida qayta yuborsa, takror yozuv yaratilmaydi
    private async Task CleanIdempotencyKeysAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var removed = await scope.ServiceProvider.GetRequiredService<IIdempotencyStore>()
            .DeleteOlderThanAsync(DateTimeOffset.UtcNow.AddHours(-24), ct);
        if (removed > 0)
        {
            _logger.LogInformation("Eskirgan {Count} ta Idempotency-Key o'chirildi.", removed);
        }
    }

    private async Task CleanPendingUploadsAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var storage = scope.ServiceProvider.GetRequiredService<IFileStorageService>();

        var stale = await uow.ListStalePendingUploadsAsync(DateTimeOffset.UtcNow - PendingUploadLifetime, BatchSize, ct);
        var removed = 0;
        foreach (var key in stale)
        {
            // Avval yozuvni "sarflaymiz": shu paytda kimdir aynan shu kalit bilan bron yaratayotgan bo'lsa,
            // faqat bittasi yutadi va bronga biriktirilgan fayl o'chirib yuborilmaydi.
            if (!await uow.ConsumePendingUploadAsync(key, ct))
            {
                continue;
            }

            try
            {
                await storage.DeleteAsync(key, ct);
                removed++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Biriktirilmagan retsept faylini o'chirib bo'lmadi.");
            }
        }

        if (removed > 0)
        {
            _logger.LogInformation("{Count} ta biriktirilmagan retsept fayli o'chirildi.", removed);
        }
    }

    private async Task CleanAuditLogsAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        if (!await uow.TryClaimDailyJobAsync("audit-retention", ClinicClock.Today, ct))
        {
            return;
        }

        var cutoff = DateTimeOffset.UtcNow.AddDays(-_auditRetentionDays);
        var deleted = await uow.AuditLogs.Query().Where(a => a.CreatedAt < cutoff).ExecuteDeleteAsync(ct);
        if (deleted > 0)
        {
            _logger.LogInformation("{Count} ta eski audit yozuvi o'chirildi ({Days} kundan eski).", deleted, _auditRetentionDays);
        }
    }
}

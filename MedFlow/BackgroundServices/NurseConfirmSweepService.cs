using MedFlow.Application.MedFlowServis.BookingServices.Concrete;

namespace MedFlow.BackgroundServices;

/// <summary>
/// Har daqiqada: hamshira 10 daqiqa ichida "Qabul qildim" bosmagan "Yangi" bronlarni shu vaqtga mos va bo'sh
/// boshqa hamshiraga o'tkazadi (adminga xabar bilan). Bo'sh hamshira bo'lmasa - adminga bir marta ogohlantirish.
/// Bir nechta nusxada ishlasa ham xavfsiz: har bron yozuv qulfi ostida qayta tekshiriladi.
/// </summary>
public class NurseConfirmSweepService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NurseConfirmSweepService> _logger;

    public NurseConfirmSweepService(IServiceScopeFactory scopeFactory, ILogger<NurseConfirmSweepService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var bookings = scope.ServiceProvider.GetRequiredService<IBookingService>();
                var moved = await bookings.ReassignUnconfirmedAsync(stoppingToken);

                if (moved > 0)
                {
                    _logger.LogInformation("{Count} ta bron qabul qilinmagani uchun boshqa hamshiraga o'tkazildi.", moved);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "NurseConfirmSweepService bir marta ishlashda xatolikka uchradi.");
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
}

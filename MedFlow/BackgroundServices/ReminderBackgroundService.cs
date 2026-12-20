using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.MedFlowServis.ReminderServices.Concrete;

namespace MedFlow.BackgroundServices;

/// <summary>
/// Telegram eslatmalari (2.1):
/// - har 5 daqiqada: 60 daqiqa ichida boshlanadigan seans/bron uchun bemorga eslatma;
/// - har kuni 07:30 dan keyin: hamshiralarga bugungi tashriflar ro'yxati;
/// - har kuni 08:00 dan keyin: adminlarga kam qolgan / muddati yaqin dorilar.
/// Kunlik xabarlar shu kun uchun bir marta (xotirada belgilanadi) va faqat ish boshlanish oynasida
/// (10:00 gacha) yuboriladi - server kech yoqilsa, eskirgan "xayrli tong" ketmaydi.
/// </summary>
public class ReminderBackgroundService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan VisitLead = TimeSpan.FromMinutes(60);
    private static readonly TimeOnly NurseAgendaAt = new(7, 30);
    private static readonly TimeOnly AdminDigestAt = new(8, 0);
    private static readonly TimeOnly DailyWindowEnd = new(10, 0);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReminderBackgroundService> _logger;

    // Xotiradagi belgi - bazaga har 5 daqiqada bormaslik uchun; haqiqiy "bir kunda bir marta" kafolati
    // bazada (JOB_RUNS): qayta ishga tushganda yoki ikkinchi nusxada xabar takror ketmaydi.
    private DateOnly? _nurseAgendaSentOn;
    private DateOnly? _adminDigestSentOn;

    public ReminderBackgroundService(IServiceScopeFactory scopeFactory, ILogger<ReminderBackgroundService> logger)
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
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "ReminderBackgroundService xatolikka uchradi.");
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

    private async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var reminders = scope.ServiceProvider.GetRequiredService<IReminderService>();

        var sent = await reminders.SendUpcomingVisitRemindersAsync(VisitLead, ct);
        if (sent > 0)
        {
            _logger.LogInformation("{Count} ta tashrif uchun eslatma yuborildi.", sent);
        }

        var today = ClinicClock.Today;
        var time = TimeOnly.FromDateTime(ClinicClock.Now.DateTime);

        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        if (_nurseAgendaSentOn != today && time >= NurseAgendaAt && time < DailyWindowEnd)
        {
            _nurseAgendaSentOn = today;
            if (await uow.TryClaimDailyJobAsync("nurse-agenda", today, ct))
            {
                var nurses = await reminders.SendNurseDailyAgendaAsync(ct);
                _logger.LogInformation("Bugungi jadval {Count} ta hamshiraga yuborildi.", nurses);
            }
        }

        if (_adminDigestSentOn != today && time >= AdminDigestAt && time < DailyWindowEnd)
        {
            _adminDigestSentOn = today;
            if (await uow.TryClaimDailyJobAsync("admin-stock-digest", today, ct))
            {
                await reminders.SendAdminStockDigestAsync(ct);
            }
        }
    }
}

using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.BookingServices;
using MedFlow.Application.MedFlowServis.BookingServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseServices;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Bitta hamshiraga bir vaqtga ikkita bron tushmaydi - ketma-ket ham, bir vaqtda kelganda ham.</summary>
[Collection("db")]
public class BookingTests
{
    private readonly TestDatabase _db;
    public BookingTests(TestDatabase db) => _db = db;

    private async Task<int> NewNurseAsync()
    {
        await using var scope = _db.NewScope();
        var nurse = await scope.ServiceProvider.GetRequiredService<INurseService>().CreateAsync(new CreateNurseRequest
        {
            FullName = "Test Xodim", Type = NurseType.Adult, Gender = Gender.Female,
            Phone = "+99894" + Random.Shared.Next(1_000_000, 9_999_999), Specialization = "test",
            ExperienceStartDate = ClinicClock.Today.ToDateTime(TimeOnly.MinValue), Password = "Parol12345",
        });
        return nurse!.Id;
    }

    private static CreateBookingRequest Request(int nurseId, string date, string time) => new()
    {
        FullName = "Test Bemor", Phone = "+99895" + Random.Shared.Next(1_000_000, 9_999_999),
        PatientType = BookingConstants.PatientTypeAdult, ServiceType = BookingConstants.ServiceTypeClinic,
        NurseId = nurseId, BookingDate = date, BookingTime = time,
    };

    private async Task<(BookingDto? Result, IBookingService Service)> CreateAsync(CreateBookingRequest request)
    {
        await using var scope = _db.NewScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();
        return (await service.CreateAsync(request), service);
    }

    private static string Tomorrow => ClinicClock.Today.AddDays(1).ToString("yyyy-MM-dd");

    [Fact]
    public async Task SameNurseSameTime_SecondBookingRejected_OtherTimeAccepted()
    {
        var nurseId = await NewNurseAsync();

        Assert.NotNull((await CreateAsync(Request(nurseId, Tomorrow, "10:00"))).Result);

        var (second, service) = await CreateAsync(Request(nurseId, Tomorrow, "10:00"));
        Assert.Null(second);
        Assert.Contains(service.Errors, e => e.ToString().Contains("band"));

        Assert.NotNull((await CreateAsync(Request(nurseId, Tomorrow, "15:00"))).Result);
    }

    [Fact]
    public async Task ReceivePayment_ByBankTransfer_NotifiesPatientAndNurse_AndShowsOnDashboard()
    {
        var nurseId = await NewNurseAsync();
        var booking = (await CreateAsync(Request(nurseId, Tomorrow, "11:00"))).Result!;

        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<IBookingService>();
        var fake = (FakeNotifications)sp.GetRequiredService<MedFlow.Application.Common.Interfaces.INotificationSender>();
        var paid = await service.ReceivePaymentAsync(booking.Id,
            new ReceiveBookingPaymentRequest { Amount = booking.GrandTotal, Method = PaymentMethod.BankTransfer }, null);

        Assert.Equal(0m, paid!.Debt);
        Assert.Contains(fake.Messages, m => m.Contains($"bron #{booking.Id}.") && m.Contains("hisob raqam") && m.Contains("Rahmat"));
        Assert.Contains(fake.NurseMessages, m => m.NurseId == nurseId && m.Message.Contains($"Bron #{booking.Id},") && m.Message.Contains("To'liq to'landi"));

        var overview = await sp.GetRequiredService<MedFlow.Application.MedFlowServis.DashboardServices.Concrete.IDashboardService>().GetOverviewAsync();
        var order = Assert.Single(overview.RecentOrders, o => o.Id == booking.Id);
        Assert.Equal(order.Total, order.PaidTotal);
        Assert.Equal(new[] { PaymentMethod.BankTransfer }, order.PaymentMethods);

        // Ikkinchi marta "to'landi" qilib bo'lmaydi va xabar ham ketmaydi
        var sent = fake.Messages.Count;
        Assert.Null(await service.ReceivePaymentAsync(booking.Id, new ReceiveBookingPaymentRequest { Amount = 1m }, null));
        Assert.Equal(sent, fake.Messages.Count);
    }

    [Fact]
    public async Task ReceivePayment_HalfCashHalfCard_SavesBothParts_WithOneMessage()
    {
        var nurseId = await NewNurseAsync();
        var booking = (await CreateAsync(Request(nurseId, Tomorrow, "12:00"))).Result!;
        var half = booking.GrandTotal / 2;
        static ReceiveBookingPaymentRequest Split(decimal cash, decimal card) => new()
        {
            Parts = new() { new() { Amount = cash, Method = PaymentMethod.Cash }, new() { Amount = card, Method = PaymentMethod.Card } }
        };

        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var fake = (FakeNotifications)sp.GetRequiredService<MedFlow.Application.Common.Interfaces.INotificationSender>();

        // Qarzdan ko'p, kam yoki bir qismi 0 bo'lsa - hech narsa yozilmaydi
        foreach (var (bad, message) in new[]
                 {
                     (Split(half, half + 1), "to'g'ri kelmadi"),
                     (Split(half, half - 1), "to'g'ri kelmadi"),
                     (Split(booking.GrandTotal, 0), "0 dan katta")
                 })
        {
            await using var badScope = _db.NewScope();
            var badService = badScope.ServiceProvider.GetRequiredService<IBookingService>();
            Assert.Null(await badService.ReceivePaymentAsync(booking.Id, bad, null));
            Assert.Contains(badService.Errors, e => e.ToString().Contains(message));
        }

        var paid = await sp.GetRequiredService<IBookingService>().ReceivePaymentAsync(booking.Id, Split(half, half), null);
        Assert.Equal(0m, paid!.Debt);
        Assert.Equal(new[] { (half, PaymentMethod.Cash), (half, PaymentMethod.Card) }, paid.Payments.Select(p => (p.Amount, p.Method)));
        var toNurse = Assert.Single(fake.NurseMessages, m => m.NurseId == nurseId && m.Message.Contains("to'lovi qabul qilindi"));
        Assert.Contains("naqd", toNurse.Message);
        Assert.Contains(" + karta", toNurse.Message);

        var overview = await sp.GetRequiredService<MedFlow.Application.MedFlowServis.DashboardServices.Concrete.IDashboardService>().GetOverviewAsync();
        Assert.Equal(new[] { PaymentMethod.Cash, PaymentMethod.Card }, Assert.Single(overview.RecentOrders, o => o.Id == booking.Id).PaymentMethods);
    }

    [Fact]
    public async Task PastTime_IsRejected()
    {
        var nurseId = await NewNurseAsync();
        var yesterday = ClinicClock.Today.AddDays(-1).ToString("yyyy-MM-dd");
        Assert.Null((await CreateAsync(Request(nurseId, yesterday, "10:00"))).Result);
    }

    /// <summary>10 bemor bir vaqtda, har biri boshqa hamshiraga - hammasi o'tadi va bir-birini kutib qolmaydi.</summary>
    [Fact]
    public async Task TenPatientsAtOnce_DifferentNurses_AllSucceedQuickly()
    {
        var nurseIds = new List<int>();
        for (var i = 0; i < 10; i++) nurseIds.Add(await NewNurseAsync());

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var results = await Task.WhenAll(nurseIds.Select(id => CreateAsync(Request(id, Tomorrow, "12:00"))));
        watch.Stop();

        Assert.All(results, r => Assert.NotNull(r.Result));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"10 ta bron {watch.Elapsed.TotalSeconds:F1} s davom etdi");
    }

    /// <summary>10 bemor bir vaqtda bitta hamshiraning turli soatlariga - hammasi o'tadi (navbat bilan, lekin tez).</summary>
    [Fact]
    public async Task TenPatientsAtOnce_SameNurseDifferentTimes_AllSucceed()
    {
        var nurseId = await NewNurseAsync();
        var times = Enumerable.Range(8, 10).Select(h => $"{h:00}:00");
        var results = await Task.WhenAll(times.Select(time => CreateAsync(Request(nurseId, Tomorrow, time))));
        Assert.All(results, r => Assert.NotNull(r.Result));
    }

    /// <summary>Bitta raqam bilan bir vaqtda 5 ta har xil hamshiraga - ochiq bronlar chegarasidan oshmaydi.</summary>
    [Fact]
    public async Task SamePhoneParallel_RespectsOpenBookingsLimit()
    {
        var phone = "+99897" + Random.Shared.Next(1_000_000, 9_999_999);
        var nurseIds = new List<int>();
        for (var i = 0; i < 5; i++) nurseIds.Add(await NewNurseAsync());

        var results = await Task.WhenAll(nurseIds.Select(id =>
        {
            var request = Request(id, Tomorrow, "13:00");
            request.Phone = phone;
            return CreateAsync(request);
        }));
        Assert.Equal(BookingConstants.MaxOpenBookingsPerPhone, results.Count(r => r.Result is not null));
    }

    [Fact]
    public async Task ParallelRequestsForSameSlot_OnlyOneSucceeds()
    {
        var nurseId = await NewNurseAsync();
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CreateAsync(Request(nurseId, Tomorrow, "11:00"))));
        Assert.Equal(1, results.Count(r => r.Result is not null));
    }
}

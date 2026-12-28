using System.Security.Claims;
using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.BookingServices;
using MedFlow.Application.MedFlowServis.BookingServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseServices;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.Application.MedFlowServis.PatientServices;
using MedFlow.Application.MedFlowServis.PatientServices.Concrete;
using MedFlow.Controllers;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>
/// Hamshira biriktirish (9-bo'lim): avtomatik tanlash, "Qabul qildim", 10 daqiqada javob bo'lmasa boshqa
/// hamshiraga o'tish, admin o'tkazishi, faqat biriktirilgan hamshira yakunlashi va oila a'zolari.
/// </summary>
[Collection("db")]
public class NurseAssignmentTests
{
    private readonly TestDatabase _db;
    public NurseAssignmentTests(TestDatabase db) => _db = db;

    private static string Day(int plus) => ClinicClock.Today.AddDays(plus).ToString("yyyy-MM-dd");

    /// <summary>
    /// Boshqa testlarning hamshiralari avtomatik tanlashga aralashmasin: hammasini nofaol qilamiz
    /// ("db" kolleksiyasidagi testlar ketma-ket ishlaydi, har test o'z hamshiralarini yaratadi).
    /// </summary>
    private async Task IsolateAsync()
    {
        await using var scope = _db.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
        await db.Nurses.Where(n => n.IsActive).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsActive, false));
    }

    private async Task<int> NewNurseAsync(Gender gender = Gender.Female, NurseType type = NurseType.Adult, string name = "Test Xodim")
    {
        await using var scope = _db.NewScope();
        var nurse = await scope.ServiceProvider.GetRequiredService<INurseService>().CreateAsync(new CreateNurseRequest
        {
            FullName = name, Type = type, Gender = gender,
            Phone = "+99894" + Random.Shared.Next(1_000_000, 9_999_999), Specialization = "test",
            ExperienceStartDate = ClinicClock.Today.ToDateTime(TimeOnly.MinValue), Password = "Parol12345",
        });
        Assert.NotNull(nurse);
        return nurse!.Id;
    }

    private static CreateBookingRequest Request(int? nurseId, string date, string time, Gender? gender = null) => new()
    {
        FullName = "Test Bemor", Phone = "+99895" + Random.Shared.Next(1_000_000, 9_999_999),
        PatientType = BookingConstants.PatientTypeAdult, ServiceType = BookingConstants.ServiceTypeClinic,
        NurseId = nurseId, NurseGender = gender, BookingDate = date, BookingTime = time,
    };

    private async Task<(BookingDto? Result, IBookingService Service)> CreateAsync(CreateBookingRequest request)
    {
        await using var scope = _db.NewScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();
        return (await service.CreateAsync(request), service);
    }

    private async Task<T> WithBookingsAsync<T>(Func<IBookingService, Task<T>> action)
    {
        await using var scope = _db.NewScope();
        return await action(scope.ServiceProvider.GetRequiredService<IBookingService>());
    }

    /// <summary>Bronni "10 daqiqadan ko'proq oldin biriktirilgan" qilib qo'yadi.</summary>
    private async Task AgeAssignmentAsync(long bookingId, int minutes = 11)
    {
        await using var scope = _db.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
        var at = DateTimeOffset.UtcNow.AddMinutes(-minutes);
        await db.Bookings.Where(b => b.Id == bookingId).ExecuteUpdateAsync(s => s.SetProperty(b => b.NurseAssignedAt, at));
    }

    private async Task<MedFlow.Domain.Entities.Booking> LoadAsync(long bookingId)
    {
        await using var scope = _db.NewScope();
        return await scope.ServiceProvider.GetRequiredService<MedFlowDbContext>().Bookings.AsNoTracking().SingleAsync(b => b.Id == bookingId);
    }

    // ---------- Avtomatik tanlash ----------

    [Fact]
    public async Task Auto_PicksLeastLoadedFreeNurse()
    {
        await IsolateAsync();
        var busy = await NewNurseAsync(name: "Band Hamshira");
        var free = await NewNurseAsync(name: "Bosh Hamshira");
        Assert.NotNull((await CreateAsync(Request(busy, Day(2), "09:00"))).Result);

        var (auto, _) = await CreateAsync(Request(null, Day(2), "14:00", Gender.Female));

        Assert.NotNull(auto);
        Assert.Equal(free, auto!.NurseId);
        Assert.NotNull(auto.NurseAssignedAt);
        Assert.Null(auto.NurseConfirmedAt);
    }

    [Fact]
    public async Task Auto_RespectsGender_AndSuggestsNearestTimesWhenNobodyFree()
    {
        await IsolateAsync();
        var female = await NewNurseAsync(Gender.Female);
        var male = await NewNurseAsync(Gender.Male);
        Assert.NotNull((await CreateAsync(Request(female, Day(3), "10:00"))).Result);

        // Ayol hamshira band - boshqa jinsdagi taklif qilinmaydi, eng yaqin bo'sh vaqtlar aytiladi
        var (none, service) = await CreateAsync(Request(null, Day(3), "10:00", Gender.Female));
        Assert.Null(none);
        Assert.Contains(service.Errors, e => e.ToString().Contains("Eng yaqin bo'sh vaqtlar"));

        var (toMale, _) = await CreateAsync(Request(null, Day(3), "10:00", Gender.Male));
        Assert.Equal(male, toMale!.NurseId);
    }

    [Fact]
    public async Task Available_ListsFreeNurses_OrSuggestsTimes()
    {
        await IsolateAsync();
        var nurse = await NewNurseAsync();
        Assert.NotNull((await CreateAsync(Request(nurse, Day(4), "10:00"))).Result);

        await using var scope = _db.NewScope();
        var availability = scope.ServiceProvider
            .GetRequiredService<MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete.INurseAvailabilityService>();
        var slot = new DateTimeOffset(ClinicClock.Today.AddDays(4).ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);

        Assert.Empty(await availability.FindFreeNursesAsync(NurseType.Adult, Gender.Female, slot, isHome: false));

        var times = await availability.SuggestFreeTimesAsync(NurseType.Adult, Gender.Female, slot, isHome: false);
        Assert.NotEmpty(times);
        // 10:00 dagi tashrif 30 daqiqa: eng yaqin bo'sh vaqt 10:30, band vaqtning o'zi taklif qilinmaydi
        Assert.Equal(slot.AddMinutes(30), times[0]);
        Assert.DoesNotContain(slot, times);
    }

    /// <summary>2 ta bo'sh hamshira, 6 bemor bir vaqtda "istalgan hamshira" - roppa-rosa 2 tasi o'tadi, ikki xil hamshiraga.</summary>
    [Fact]
    public async Task Auto_ParallelRequests_NeverDoubleBookANurse()
    {
        await IsolateAsync();
        await NewNurseAsync();
        await NewNurseAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => CreateAsync(Request(null, Day(5), "11:00", Gender.Female))));

        var ok = results.Where(r => r.Result is not null).Select(r => r.Result!).ToList();
        Assert.Equal(2, ok.Count);
        Assert.Equal(2, ok.Select(b => b.NurseId).Distinct().Count());
    }

    // ---------- "Qabul qildim" ----------

    [Fact]
    public async Task NewBooking_NotifiesOnlyAssignedNurse_WithAcceptButton()
    {
        await IsolateAsync();
        var nurse = await NewNurseAsync();
        var other = await NewNurseAsync();
        var (booking, _) = await CreateAsync(Request(nurse, Day(2), "16:00"));

        lock (_db.Notifications.NurseMessages)
        {
            var mine = _db.Notifications.NurseMessages.Where(m => m.Message.Contains($"#{booking!.Id}:")).ToList();
            Assert.All(mine, m => Assert.Equal(nurse, m.NurseId));
            var withButton = Assert.Single(mine, m => m.Buttons is not null);
            Assert.Equal($"{TelegramActions.NurseAcceptBooking}:{booking!.Id}", withButton.Buttons![0][0].CallbackData);
            Assert.DoesNotContain(_db.Notifications.NurseMessages, m => m.NurseId == other);
        }
    }

    [Fact]
    public async Task Confirm_OnlyAssignedNurse_AndSecondClickChangesNothing()
    {
        await IsolateAsync();
        var nurse = await NewNurseAsync();
        var other = await NewNurseAsync();
        var (booking, _) = await CreateAsync(Request(nurse, Day(2), "17:00"));

        var (wrong, wrongService) = await WithBookingsAsync(async s => (await s.NurseConfirmAsync(booking!.Id, other), s));
        Assert.Null(wrong);
        Assert.False(wrongService.IsValid);

        Assert.Equal("Yangi", booking!.Status);
        Assert.NotNull(await WithBookingsAsync(s => s.NurseConfirmAsync(booking!.Id, nurse)));
        var confirmedAt = (await LoadAsync(booking!.Id)).NurseConfirmedAt;
        Assert.NotNull(confirmedAt);

        // Holat nomi hamma ro'yxatda "Qabul qilindi", ID esa CREATED - bemor hali kelmagan
        var journal = Assert.Single(await WithBookingsAsync(s => s.ListAsync(nurse)), b => b.Id == booking.Id);
        Assert.Equal("Qabul qilindi", journal.Status);
        Assert.Equal(StatusIdConst.CREATED, journal.StatusId);
        var mine = Assert.Single(await WithBookingsAsync(s => s.GetListBronAsync(0, includeAll: true)), b => b.Id == booking.Id);
        Assert.Equal("Qabul qilindi", mine.Status);
        await using (var scope = _db.NewScope())
        {
            var patients = scope.ServiceProvider.GetRequiredService<IPatientService>();
            var sessions = scope.ServiceProvider.GetRequiredService<MedFlow.Application.MedFlowServis.SessionServices.Concrete.ISessionService>();
            Assert.Contains(await sessions.GetNurseDayAsync(nurse, ClinicClock.Today.AddDays(2)), i => i.Status == "Qabul qilindi");
            Assert.Equal("Qabul qilindi", Assert.Single(await patients.GetListAsync(), p => p.Id == booking.Id).Status);
        }

        // Ikkinchi bosish ham muvaffaqiyatli, lekin qabul qilingan vaqt o'zgarmaydi
        Assert.NotNull(await WithBookingsAsync(s => s.NurseConfirmAsync(booking.Id, nurse)));
        Assert.Equal(confirmedAt, (await LoadAsync(booking.Id)).NurseConfirmedAt);
    }

    // ---------- 10 daqiqada javob bo'lmasa ----------

    [Fact]
    public async Task Unconfirmed_After10Minutes_MovesToOtherFreeNurse_OldNurseCannotConfirm()
    {
        await IsolateAsync();
        var slow = await NewNurseAsync(name: "Sekin Hamshira");
        var (booking, _) = await CreateAsync(Request(slow, Day(2), "12:00"));
        var spare = await NewNurseAsync(name: "Zaxira Hamshira");
        await AgeAssignmentAsync(booking!.Id);

        var moved = await WithBookingsAsync(s => s.ReassignUnconfirmedAsync());

        Assert.True(moved >= 1);
        var after = await LoadAsync(booking.Id);
        Assert.Equal(spare, after.NurseId);
        Assert.Null(after.NurseConfirmedAt);
        Assert.Contains($",{slow},", after.SkippedNurseIds);
        Assert.Contains(_db.Notifications.AdminMessages, m => m.Contains($"#{booking.Id}") && m.Contains("Zaxira Hamshira"));
        lock (_db.Notifications.NurseMessages)
        {
            Assert.Contains(_db.Notifications.NurseMessages, m => m.NurseId == spare && m.Buttons is not null && m.Message.Contains($"#{booking.Id}:"));
        }

        // Eski hamshira endi bu bronni qabul qila olmaydi
        Assert.Null(await WithBookingsAsync(s => s.NurseConfirmAsync(booking.Id, slow)));
        // Yangi hamshira qabul qiladi
        Assert.NotNull(await WithBookingsAsync(s => s.NurseConfirmAsync(booking.Id, spare)));
    }

    [Fact]
    public async Task Unconfirmed_NobodyFree_AlertsAdminOnce_AndBookingStays()
    {
        await IsolateAsync();
        var only = await NewNurseAsync();
        var (booking, _) = await CreateAsync(Request(only, Day(2), "13:00"));
        await AgeAssignmentAsync(booking!.Id);

        await WithBookingsAsync(s => s.ReassignUnconfirmedAsync());
        await WithBookingsAsync(s => s.ReassignUnconfirmedAsync());

        var after = await LoadAsync(booking.Id);
        Assert.Equal(only, after.NurseId);
        Assert.NotNull(after.AssignAlertSentAt);
        Assert.Single(_db.Notifications.AdminMessages, m => m.Contains($"Bron #{booking.Id} ") && m.Contains("topilmadi"));
    }

    [Fact]
    public async Task Confirmed_OrRecent_BookingsAreNotMoved()
    {
        await IsolateAsync();
        var nurse = await NewNurseAsync();
        await NewNurseAsync();
        var (confirmed, _) = await CreateAsync(Request(nurse, Day(2), "08:00"));
        var (recent, _) = await CreateAsync(Request(nurse, Day(2), "18:00"));
        await WithBookingsAsync(s => s.NurseConfirmAsync(confirmed!.Id, nurse));
        await AgeAssignmentAsync(confirmed!.Id);
        await AgeAssignmentAsync(recent!.Id, minutes: 5);

        await WithBookingsAsync(s => s.ReassignUnconfirmedAsync());

        Assert.Equal(nurse, (await LoadAsync(confirmed.Id)).NurseId);
        Assert.Equal(nurse, (await LoadAsync(recent.Id)).NurseId);
    }

    // ---------- Admin o'tkazishi va yakunlash huquqi ----------

    [Fact]
    public async Task AdminReassign_NeedsReason_AndFreeTarget()
    {
        await IsolateAsync();
        var first = await NewNurseAsync();
        var second = await NewNurseAsync();
        var (booking, _) = await CreateAsync(Request(first, Day(6), "10:00"));
        var (blocker, _) = await CreateAsync(Request(second, Day(6), "10:00"));
        Assert.NotNull(blocker);

        Assert.Null(await WithBookingsAsync(s => s.ReassignAsync(booking!.Id, second, "")));
        // Ikkinchi hamshira shu vaqtda band
        Assert.Null(await WithBookingsAsync(s => s.ReassignAsync(booking!.Id, second, "Kasal bo'lib qoldi")));

        var third = await NewNurseAsync();
        var moved = await WithBookingsAsync(s => s.ReassignAsync(booking!.Id, third, "Kasal bo'lib qoldi"));
        Assert.Equal(third, moved!.NurseId);
        Assert.Equal("Kasal bo'lib qoldi", moved.ReassignReason);
        Assert.Null(moved.NurseConfirmedAt);
    }

    private static ClaimsPrincipal Principal(string role, int? nurseId = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "1"), new(ClaimTypes.Role, role) };
        if (nurseId is { } id) claims.Add(new Claim("linkedNurseId", id.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private async Task<IActionResult?> UpdateStatusAsControllerAsync(long bookingId, int statusId, ClaimsPrincipal user)
    {
        await using var scope = _db.NewScope();
        var controller = new BookingsController(
            scope.ServiceProvider.GetRequiredService<IBookingService>(),
            scope.ServiceProvider.GetRequiredService<IPatientService>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };
        var result = await controller.UpdateStatus(bookingId, new UpdateBookingStatusRequest { StatusId = statusId }, CancellationToken.None);
        return result.Result;
    }

    [Fact]
    public async Task OnlyAssignedNurse_CanFinish_AdminCannot()
    {
        await IsolateAsync();
        var nurse = await NewNurseAsync();
        var (booking, _) = await CreateAsync(Request(nurse, Day(2), "19:00"));
        Assert.IsType<OkObjectResult>(await UpdateStatusAsControllerAsync(booking!.Id, StatusIdConst.ACCEPTED, Principal("AdultNurse", nurse)));

        var byAdmin = await UpdateStatusAsControllerAsync(booking.Id, StatusIdConst.FINISHED, Principal("Admin"));
        Assert.IsNotType<OkObjectResult>(byAdmin);
        Assert.Equal(StatusIdConst.ACCEPTED, (await LoadAsync(booking.Id)).StatusId);

        Assert.Null((await LoadAsync(booking.Id)).ReceiptSentToAdmin);
        _db.Notifications.AdminsLinked = false; // admin botga ulanmagan - belgi "yetmadi" bo'lishi kerak
        IActionResult? byNurse;
        try
        {
            byNurse = await UpdateStatusAsControllerAsync(booking.Id, StatusIdConst.FINISHED, Principal("AdultNurse", nurse));
        }
        finally
        {
            _db.Notifications.AdminsLinked = true;
        }
        Assert.IsType<OkObjectResult>(byNurse);
        var after = await LoadAsync(booking.Id);
        Assert.Equal(StatusIdConst.FINISHED, after.StatusId);
        Assert.NotNull(after.NurseConfirmedAt);

        Assert.True(after.ReceiptSentToPatient);
        Assert.True(after.ReceiptSentToNurse);
        Assert.False(after.ReceiptSentToAdmin);

        // Chek uch tomonga ketadi: bemor, shu hamshira va adminlar (xodimlarnikida bemor ismi bor)
        var title = $"🧾 Chek (bron #{booking.Id},";
        Assert.Single(_db.Notifications.Messages, m => m.StartsWith(title) && m.Contains("Sog'ayib keting"));
        var toNurse = Assert.Single(_db.Notifications.NurseMessages, m => m.Message.StartsWith(title));
        Assert.Equal(nurse, toNurse.NurseId);
        Assert.Contains($"Bemor: {after.FullName}", toNurse.Message);
        Assert.Equal(toNurse.Message, Assert.Single(_db.Notifications.AdminMessages, m => m.StartsWith(title)));
    }

    [Fact]
    public async Task Finish_WhenPatientPhoneIsAdmins_SendsOneReceiptAndNoRating()
    {
        await IsolateAsync();
        var nurse = await NewNurseAsync();
        var (booking, _) = await CreateAsync(Request(nurse, Day(2), "18:00"));
        Assert.IsType<OkObjectResult>(await UpdateStatusAsControllerAsync(booking!.Id, StatusIdConst.ACCEPTED, Principal("AdultNurse", nurse)));

        _db.Notifications.AdminChatPhone = (await LoadAsync(booking.Id)).Phone;
        var ratingsBefore = _db.Notifications.PhoneMessages.Count;
        try
        {
            Assert.IsType<OkObjectResult>(await UpdateStatusAsControllerAsync(booking.Id, StatusIdConst.FINISHED, Principal("AdultNurse", nurse)));
        }
        finally
        {
            _db.Notifications.AdminChatPhone = null;
        }

        var title = $"🧾 Chek (bron #{booking.Id},";
        Assert.Single(_db.Notifications.AdminMessages, m => m.StartsWith(title));
        Assert.Single(_db.Notifications.NurseMessages, m => m.Message.StartsWith(title));
        Assert.DoesNotContain(_db.Notifications.Messages, m => m.StartsWith(title) && m.Contains("Sog'ayib keting"));
        Assert.Equal(ratingsBefore, _db.Notifications.PhoneMessages.Count);
        Assert.True((await LoadAsync(booking.Id)).ReceiptSentToPatient);
    }

    // ---------- Bitta raqamda bir nechta bemor ----------

    [Fact]
    public async Task Family_ChildBooking_UsesChildCard_AndPediatricType()
    {
        await IsolateAsync();
        var pediatric = await NewNurseAsync(type: NurseType.Pediatric);
        var phone = "+99897" + Random.Shared.Next(1_000_000, 9_999_999);

        long ownerId;
        await using (var scope = _db.NewScope())
        {
            var patients = scope.ServiceProvider.GetRequiredService<IPatientService>();
            var owner = await patients.CreateAsync(new CreatePatientRequest
            {
                FullName = "Ota Onayev", Phone = phone, BirthDate = new DateTime(1985, 5, 1), Allergies = "",
            });
            ownerId = owner!.Id;

            Assert.Null(await patients.AddFamilyMemberAsync(ownerId, new AddFamilyMemberRequest
            {
                FullName = "Kim Bu", BirthDate = new DateTime(2018, 1, 1), Relation = "qo'shni",
            }));
        }

        FamilyMemberDto child;
        await using (var scope = _db.NewScope())
        {
            var patients = scope.ServiceProvider.GetRequiredService<IPatientService>();
            child = (await patients.AddFamilyMemberAsync(ownerId, new AddFamilyMemberRequest
            {
                FullName = "Farzand Onayev", BirthDate = ClinicClock.Today.AddYears(-6).ToDateTime(TimeOnly.MinValue), Relation = "child",
            }))!;
            Assert.True(child.IsMinor);

            var family = await patients.ListFamilyAsync(ownerId);
            Assert.Equal(2, family.Count);
            Assert.Equal("self", family[0].Relation);
            Assert.Contains(family, m => m.Id == child.Id && m.Relation == "child");
            Assert.True(await patients.IsSelfOrChildAsync(ownerId, child.Id));
        }

        // Formada "katta" deb yuborilsa ham, bolaning kartasi tanlangani uchun pediatriya hamshirasi biriktiriladi
        var request = Request(null, Day(2), "10:00");
        request.Phone = phone;
        request.PatientId = child.Id;
        request.FullName = "Boshqa Ism";
        var (booking, service) = await CreateAsync(request);

        Assert.True(booking is not null, string.Join("; ", service.Errors));
        Assert.Equal(pediatric, booking!.NurseId);
        Assert.Equal(BookingConstants.PatientTypeChild, booking.PatientType);
        Assert.Equal("Farzand Onayev", booking.FullName);
        Assert.Equal(child.Id, booking.PatientId);
    }

    [Fact]
    public async Task Family_StrangerCardCannotBeUsedForBooking()
    {
        await IsolateAsync();
        var nurse = await NewNurseAsync();
        long strangerId;
        await using (var scope = _db.NewScope())
        {
            strangerId = (await scope.ServiceProvider.GetRequiredService<IPatientService>().CreateAsync(new CreatePatientRequest
            {
                FullName = "Begona Bemor", Phone = "+99898" + Random.Shared.Next(1_000_000, 9_999_999),
                BirthDate = new DateTime(1990, 1, 1), Allergies = "",
            }))!.Id;
        }

        await using var s = _db.NewScope();
        var controller = new BookingsController(
            s.ServiceProvider.GetRequiredService<IBookingService>(),
            s.ServiceProvider.GetRequiredService<IPatientService>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, "Patient"),
                        new Claim("linkedPatientId", (strangerId + 100_000).ToString()),
                    }, "test"))
                }
            }
        };

        var request = Request(nurse, Day(2), "11:00");
        request.PatientId = strangerId;
        var result = await controller.Create(request, CancellationToken.None);
        Assert.IsType<ForbidResult>(result.Result);
    }
}

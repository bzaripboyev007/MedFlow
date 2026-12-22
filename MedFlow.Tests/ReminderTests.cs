using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.NurseServices;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.Application.MedFlowServis.ReminderServices.Concrete;
using MedFlow.Application.Common.Interfaces;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Eslatmadagi "Bekor qilish" tugmasi faqat hali o'zgartirish mumkin bo'lganda chiqadi.</summary>
[Collection("db")]
public class ReminderTests
{
    private readonly TestDatabase _db;
    public ReminderTests(TestDatabase db) => _db = db;

    [Fact]
    public async Task BookingReminder_HidesCancelButton_WhenLessThanNoticeLeft()
    {
        int nurseId;
        await using (var scope = _db.NewScope())
        {
            var nurse = await scope.ServiceProvider.GetRequiredService<INurseService>().CreateAsync(new CreateNurseRequest
            {
                FullName = "Eslatma Xodim", Type = NurseType.Adult, Gender = Gender.Female,
                Phone = "+99894" + Random.Shared.Next(1_000_000, 9_999_999), Specialization = "test",
                ExperienceStartDate = ClinicClock.Today.ToDateTime(TimeOnly.MinValue), Password = "Parol12345",
            });
            nurseId = nurse!.Id;
        }

        var soonPhone = "+99893" + Random.Shared.Next(1_000_000, 9_999_999);
        var laterPhone = "+99893" + Random.Shared.Next(1_000_000, 9_999_999);
        await using (var scope = _db.NewScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
            db.Add(NewBooking(nurseId, soonPhone, ClinicClock.Now.AddMinutes(20)));
            db.Add(NewBooking(nurseId, laterPhone, ClinicClock.Now.AddMinutes(120)));
            await db.SaveChangesAsync();
        }

        await using (var scope = _db.NewScope())
        {
            await scope.ServiceProvider.GetRequiredService<IReminderService>().SendUpcomingVisitRemindersAsync(TimeSpan.FromHours(3));
        }

        List<(string? Phone, string Message, IReadOnlyList<IReadOnlyList<NotificationButton>> Buttons)> sent;
        lock (_db.Notifications.PhoneMessages) sent = _db.Notifications.PhoneMessages.ToList();

        var soon = Assert.Single(sent, m => m.Phone == soonPhone);
        Assert.Empty(soon.Buttons);
        Assert.Contains("klinikaga qo'ng'iroq qiling", soon.Message);

        var later = Assert.Single(sent, m => m.Phone == laterPhone);
        var button = Assert.Single(Assert.Single(later.Buttons));
        Assert.StartsWith(TelegramActions.CancelBooking + ":", button.CallbackData);
        Assert.DoesNotContain("qo'ng'iroq", later.Message);
    }

    private static Booking NewBooking(int nurseId, string phone, DateTimeOffset at) => new()
    {
        FullName = "Eslatma Bemor", Phone = phone,
        PatientType = BookingConstants.PatientTypeAdult, ServiceType = BookingConstants.ServiceTypeClinic,
        NurseId = nurseId, StatusId = StatusIdConst.CREATED,
        BookingDate = at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        BookingTime = at.ToString("HH:mm", CultureInfo.InvariantCulture),
        CreatedAt = DateTimeOffset.UtcNow,
    };
}

using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.NurseServices;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

public class NameGenderTests
{
    [Theory]
    [InlineData("Asal Karimova", Gender.Female)]
    [InlineData("Axmedova Muxlisa", Gender.Female)]
    [InlineData("Malika Karim qizi", Gender.Female)]
    [InlineData("Malikaxon Sodiq", Gender.Female)]
    [InlineData("Каримова Малика", Gender.Female)]
    [InlineData("Karimov Sardor", Gender.Male)]
    [InlineData("Sardor Karim o‘g‘li", Gender.Male)]
    [InlineData("Sardor Karim oʻgʻli", Gender.Male)]
    [InlineData("Sardor Karim o'g'li", Gender.Male)]
    [InlineData("Malika Karimov", null)] // zid belgilar - taxmin qilmaymiz
    [InlineData("Kim Li", null)]
    [InlineData("", null)]
    public void Guess_FromFullName(string name, Gender? expected) => Assert.Equal(expected, NameGender.Guess(name));
}

[Collection("db")]
public class NurseEditTests
{
    private readonly TestDatabase _db;
    public NurseEditTests(TestDatabase db) => _db = db;

    private static CreateNurseRequest NewNurse(string name, Gender gender) => new()
    {
        FullName = name,
        Type = NurseType.Adult,
        Gender = gender,
        Phone = "+99891" + Random.Shared.Next(1_000_000, 9_999_999),
        Specialization = "test",
        ExperienceStartDate = ClinicClock.Today.ToDateTime(TimeOnly.MinValue),
        Password = "Test12345",
        PricePerVisit = 70_000m,
    };

    [Fact]
    public async Task Create_RejectsFemaleNameWithMaleGender()
    {
        await using var scope = _db.NewScope();
        var service = scope.ServiceProvider.GetRequiredService<INurseService>();
        Assert.Null(await service.CreateAsync(NewNurse("Malika Soliyeva", Gender.Male)));
        Assert.Contains(service.Errors, e => e.ToString().Contains("Jinsi to'g'ri emas"));
    }

    [Fact]
    public async Task Update_ChangesNameTypeGender_AndLoginAccount()
    {
        int id;
        string phone;
        await using (var scope = _db.NewScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<INurseService>().CreateAsync(NewNurse("Malika Soliyeva", Gender.Female));
            (id, phone) = (created!.Id, created.Phone);
        }

        UpdateNurseRequest Edit(string name, Gender? gender, NurseType? type) => new()
        {
            FullName = name, Phone = phone, Specialization = "bolalar", IsActive = true, PricePerVisit = 70_000m, Gender = gender, Type = type,
        };

        await using (var scope = _db.NewScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<INurseService>();
            Assert.Null(await service.UpdateAsync(id, Edit("Malika Soliyeva", Gender.Male, null)));
            Assert.False(service.IsValid);
        }

        await using (var scope = _db.NewScope())
        {
            var dto = await scope.ServiceProvider.GetRequiredService<INurseService>()
                .UpdateAsync(id, Edit("Sardor Soliyev", Gender.Male, NurseType.Pediatric));
            Assert.NotNull(dto);
        }

        await using (var scope = _db.NewScope())
        {
            var sp = scope.ServiceProvider;
            // Toifa/jins yuborilmasa - avvalgisi saqlanadi
            Assert.NotNull(await sp.GetRequiredService<INurseService>().UpdateAsync(id, Edit("Sardor Soliyev", null, null)));
            var db = sp.GetRequiredService<MedFlowDbContext>();
            var nurse = await db.Nurses.AsNoTracking().SingleAsync(n => n.Id == id);
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.LinkedNurseId == id);
            Assert.Equal((Gender.Male, NurseType.Pediatric, "bolalar"), (nurse.Gender!.Value, nurse.Type, nurse.Specialization));
            Assert.Equal((UserRole.PediatricNurse, "Sardor Soliyev"), (user.Role, user.FullName));
        }
    }
}

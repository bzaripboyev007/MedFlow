using MedFlow.Application.Common;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Har test o'z ma'lumotini yaratadi (nomlar noyob) - testlar bir-biriga tegmaydi.</summary>
public static class Seed
{
    public sealed record CourseSetup(Nurse Nurse, Patient Patient, ServiceType Service, TreatmentCourse Course, List<Session> Sessions);

    public static async Task<CourseSetup> CourseAsync(IServiceProvider sp, int sessions = 3, LocationType location = LocationType.Clinic,
        decimal pricePerSession = 100_000m, DateTimeOffset? firstAt = null)
    {
        var db = sp.GetRequiredService<MedFlowDbContext>();
        var tag = Guid.NewGuid().ToString("N")[..8];

        var nurse = new Nurse
        {
            FullName = "Test Hamshira " + tag, Type = NurseType.Adult, Gender = Gender.Female, Phone = "+99890" + tag.GetHashCode().ToString("0000000")[^7..],
            Specialization = "test", ExperienceStartDate = DateTime.Today.AddYears(-3), Login = "n_" + tag,
            Rating = 5, PricePerVisit = 50_000m, IsActive = true, HiredAt = DateTimeOffset.UtcNow
        };
        var patient = new Patient
        {
            FullName = "Test Bemor " + tag, BirthDate = new DateTime(1990, 1, 1), Phone = "+99891" + tag.GetHashCode().ToString("0000000")[^7..],
            CreatedAt = DateTimeOffset.UtcNow
        };
        var service = new ServiceType { Name = "Test xizmat " + tag, PricePerSession = pricePerSession, IsActive = true };
        db.AddRange(nurse, patient, service);
        await db.SaveChangesAsync();

        var prescription = new Prescription
        {
            PatientId = patient.Id, FileUrl = "test/" + tag, VerifiedAt = DateTimeOffset.UtcNow,
            VerifiedByNurseId = nurse.Id, CreatedAt = DateTimeOffset.UtcNow
        };
        db.Add(prescription);
        await db.SaveChangesAsync();

        // Seanslar kelajakda, har kuni 10:00 ("devor soati": +00:00)
        var start = firstAt ?? new DateTimeOffset(ClinicClock.Today.AddDays(2).ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
        var course = new TreatmentCourse
        {
            PatientId = patient.Id, PrescriptionId = prescription.Id, PrimaryNurseId = nurse.Id, ServiceTypeId = service.Id,
            LocationType = location, Address = location == LocationType.Home ? "Test manzil" : null,
            DurationDays = sessions, TimesPerDay = 1, PreferredTimesMinutes = new[] { 600 },
            StartDate = start.Date, TotalSessions = sessions, CompletedSessions = 0,
            Status = CourseStatus.Active, CreatedAt = DateTimeOffset.UtcNow
        };
        var list = new List<Session>();
        for (var i = 0; i < sessions; i++)
        {
            var s = new Session { SeqNo = i + 1, ScheduledAt = start.AddDays(i), NurseId = nurse.Id, Status = SessionStatus.Pending };
            course.Sessions.Add(s);
            list.Add(s);
        }
        db.Add(course);
        await db.SaveChangesAsync();
        return new CourseSetup(nurse, patient, service, course, list);
    }

    public static async Task<Medicine> MedicineAsync(IServiceProvider sp, decimal price = 10_000m)
    {
        var db = sp.GetRequiredService<MedFlowDbContext>();
        var m = new Medicine { Name = "Dori " + Guid.NewGuid().ToString("N")[..8], Unit = "dona", Price = price, MinStockLevel = 0 };
        db.Add(m);
        await db.SaveChangesAsync();
        return m;
    }

    public static async Task<MedicineBatch> BatchAsync(IServiceProvider sp, Medicine medicine, int qty, DateTime expiry)
    {
        var db = sp.GetRequiredService<MedFlowDbContext>();
        var b = new MedicineBatch
        {
            MedicineId = medicine.Id, BatchNo = "B" + Guid.NewGuid().ToString("N")[..6], ExpiryDate = expiry,
            ReceivedQty = qty, RemainingQty = qty, PurchasePrice = 1000m, ReceivedAt = DateTimeOffset.UtcNow
        };
        db.Add(b);
        medicine.StockQty += qty;
        db.Update(medicine);
        await db.SaveChangesAsync();
        return b;
    }

    public static async Task<PatientMedicineWallet> WalletAsync(IServiceProvider sp, long patientId, int medicineId, int qty, WalletSource source)
    {
        var db = sp.GetRequiredService<MedFlowDbContext>();
        var w = new PatientMedicineWallet
        {
            PatientId = patientId, MedicineId = medicineId, PurchasedQty = qty, RemainingQty = qty,
            Source = source, PurchasedAt = DateTimeOffset.UtcNow
        };
        db.Add(w);
        await db.SaveChangesAsync();
        return w;
    }
}

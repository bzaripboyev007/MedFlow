using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.DataLayer.Repository.Persistence;

public class MedFlowDbContext : DbContext
{
    public MedFlowDbContext(DbContextOptions<MedFlowDbContext> options) : base(options)
    {
    }

    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Nurse> Nurses => Set<Nurse>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();
    public DbSet<TreatmentCourse> Courses => Set<TreatmentCourse>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<PatientMedicineWallet> WalletEntries => Set<PatientMedicineWallet>();
    public DbSet<MedicineIssue> MedicineIssues => Set<MedicineIssue>();
    public DbSet<ServiceType> ServiceTypes => Set<ServiceType>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<TelegramLink> TelegramLinks => Set<TelegramLink>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<EnumStatus> EnumStatuses => Set<EnumStatus>();
    public DbSet<BookingMedicine> BookingMedicines => Set<BookingMedicine>();
    public DbSet<NurseWorkSchedule> NurseWorkSchedules => Set<NurseWorkSchedule>();
    public DbSet<NurseLeave> NurseLeaves => Set<NurseLeave>();
    public DbSet<BookingPayment> BookingPayments => Set<BookingPayment>();
    public DbSet<MedicineBatch> MedicineBatches => Set<MedicineBatch>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<JobRun> JobRuns => Set<JobRun>();
    public DbSet<PendingUpload> PendingUploads => Set<PendingUpload>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<NurseFeedback> NurseFeedbacks => Set<NurseFeedback>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MedFlowDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}

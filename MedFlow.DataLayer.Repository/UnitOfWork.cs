using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Interfaces.Repositories;
using MedFlow.DataLayer.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.DataLayer.Repository;

public class UnitOfWork : IUnitOfWork
{
    private readonly MedFlowDbContext _context;

    private IPatientRepository? _patients;
    private INurseRepository? _nurses;
    private IPrescriptionRepository? _prescriptions;
    private ITreatmentCourseRepository? _courses;
    private ISessionRepository? _sessions;
    private IMedicineRepository? _medicines;
    private IPatientMedicineWalletRepository? _walletEntries;
    private IMedicineIssueRepository? _medicineIssues;
    private IServiceTypeRepository? _serviceTypes;
    private IPaymentRepository? _payments;
    private IUserRepository? _users;
    private IRefreshTokenRepository? _refreshTokens;
    private ITelegramLinkRepository? _telegramLinks;
    private IOtpCodeRepository? _otpCodes;
    private IBookingRepository? _bookings;
    private IEnumStatusRepository? _enumStatuses;
    private IBookingMedicineRepository? _bookingMedicines;
    private INurseWorkScheduleRepository? _nurseWorkSchedules;
    private INurseLeaveRepository? _nurseLeaves;
    private IBookingPaymentRepository? _bookingPayments;
    private IMedicineBatchRepository? _medicineBatches;
    private IAuditLogRepository? _auditLogs;
    private INurseFeedbackRepository? _nurseFeedbacks;

    public UnitOfWork(MedFlowDbContext context)
    {
        _context = context;
    }

    public IPatientRepository Patients => _patients ??= new Repositories.Patient.PatientRepository(_context);
    public INurseRepository Nurses => _nurses ??= new Repositories.Nurse.NurseRepository(_context);
    public IPrescriptionRepository Prescriptions => _prescriptions ??= new Repositories.Prescription.PrescriptionRepository(_context);
    public ITreatmentCourseRepository Courses => _courses ??= new Repositories.TreatmentCourse.TreatmentCourseRepository(_context);
    public ISessionRepository Sessions => _sessions ??= new Repositories.Session.SessionRepository(_context);
    public IMedicineRepository Medicines => _medicines ??= new Repositories.Medicine.MedicineRepository(_context);
    public IPatientMedicineWalletRepository WalletEntries => _walletEntries ??= new Repositories.PatientMedicineWallet.PatientMedicineWalletRepository(_context);
    public IMedicineIssueRepository MedicineIssues => _medicineIssues ??= new Repositories.MedicineIssue.MedicineIssueRepository(_context);
    public IServiceTypeRepository ServiceTypes => _serviceTypes ??= new Repositories.ServiceType.ServiceTypeRepository(_context);
    public IPaymentRepository Payments => _payments ??= new Repositories.Payment.PaymentRepository(_context);
    public IUserRepository Users => _users ??= new Repositories.User.UserRepository(_context);
    public IRefreshTokenRepository RefreshTokens => _refreshTokens ??= new Repositories.RefreshToken.RefreshTokenRepository(_context);
    public ITelegramLinkRepository TelegramLinks => _telegramLinks ??= new Repositories.TelegramLink.TelegramLinkRepository(_context);
    public IOtpCodeRepository OtpCodes => _otpCodes ??= new Repositories.OtpCode.OtpCodeRepository(_context);
    public IBookingRepository Bookings => _bookings ??= new Repositories.Booking.BookingRepository(_context);
    public IEnumStatusRepository EnumStatuses => _enumStatuses ??= new Repositories.EnumStatus.EnumStatusRepository(_context);
    public IBookingMedicineRepository BookingMedicines => _bookingMedicines ??= new Repositories.BookingMedicine.BookingMedicineRepository(_context);
    public INurseWorkScheduleRepository NurseWorkSchedules => _nurseWorkSchedules ??= new Repositories.NurseWorkSchedule.NurseWorkScheduleRepository(_context);
    public INurseLeaveRepository NurseLeaves => _nurseLeaves ??= new Repositories.NurseLeave.NurseLeaveRepository(_context);
    public IBookingPaymentRepository BookingPayments => _bookingPayments ??= new Repositories.BookingPayment.BookingPaymentRepository(_context);
    public IMedicineBatchRepository MedicineBatches => _medicineBatches ??= new Repositories.MedicineBatch.MedicineBatchRepository(_context);
    public IAuditLogRepository AuditLogs => _auditLogs ??= new Repositories.AuditLog.AuditLogRepository(_context);
    public INurseFeedbackRepository NurseFeedbacks => _nurseFeedbacks ??= new Repositories.NurseFeedback.NurseFeedbackRepository(_context);

    public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, CancellationToken ct = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(ct);
        var result = await action();
        await transaction.CommitAsync(ct);
        return result;
    }

    public Task<int> SaveChangesAsync(CancellationToken ct = default) => _context.SaveChangesAsync(ct);

    private const long ScheduleLockKey = 7_301_202_601;

    // Butun jadval - eksklyuziv (kurs yaratish, surish): shu paytda hech qanday bron yozilmaydi.
    public Task AcquireScheduleLockAsync(CancellationToken ct = default)
        => _context.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock({ScheduleLockKey})", ct);

    // Bron: butun jadval qulfining "umumiy" (shared) nusxasi - bronlar bir-birini to'smaydi, faqat kursni kutadi;
    // ustiga shu hamshiraning eksklyuziv qulfi - bitta hamshiraga ikki bron parallel yozilmaydi.
    // Tartib doim bir xil (avval umumiy, keyin hamshira), shuning uchun o'zaro kutib qolish (deadlock) bo'lmaydi.
    public async Task AcquireNurseScheduleLockAsync(int nurseId, CancellationToken ct = default)
    {
        await _context.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock_shared({ScheduleLockKey})", ct);
        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended('nurse-schedule', {(long)nurseId}))", ct);
    }

    public Task AddPendingUploadAsync(string storageKey, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        return _context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO \"ADM\".\"PENDING_UPLOADS\" (\"STORAGE_KEY\", \"CREATED_AT\") VALUES ({storageKey}, {now}) ON CONFLICT DO NOTHING", ct);
    }

    public async Task<bool> ConsumePendingUploadAsync(string storageKey, CancellationToken ct = default)
        => await _context.Set<Domain.Entities.PendingUpload>().Where(p => p.StorageKey == storageKey).ExecuteDeleteAsync(ct) == 1;

    public Task<List<string>> ListStalePendingUploadsAsync(DateTimeOffset olderThan, int take, CancellationToken ct = default)
        => _context.Set<Domain.Entities.PendingUpload>()
            .Where(p => p.CreatedAt < olderThan)
            .OrderBy(p => p.CreatedAt)
            .Select(p => p.StorageKey)
            .Take(take)
            .ToListAsync(ct);

    public Task RemovePendingUploadAsync(string storageKey, CancellationToken ct = default)
        => _context.Set<Domain.Entities.PendingUpload>().Where(p => p.StorageKey == storageKey).ExecuteDeleteAsync(ct);

    public async Task<bool> TryClaimDailyJobAsync(string jobName, DateOnly day, CancellationToken ct = default)
    {
        // DateOnly to'g'ridan-to'g'ri beriladi (PostgreSQL "date"): DateTime berilsa, Npgsql uni timestamptz deb olib xato beradi
        var now = DateTimeOffset.UtcNow;
        var inserted = await _context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO \"ADM\".\"JOB_RUNS\" (\"NAME\", \"RUN_DATE\", \"CREATED_AT\") VALUES ({jobName}, {day}, {now}) ON CONFLICT DO NOTHING", ct);
        return inserted == 1;
    }

    public Task AcquireRecordLockAsync(string scope, long id, CancellationToken ct = default)
        => _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({scope}, {id}))", ct);
}

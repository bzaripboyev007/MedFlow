using MedFlow.Application.Common.Interfaces.Repositories;

namespace MedFlow.Application.Common.Interfaces;

public interface IUnitOfWork
{
    IPatientRepository Patients { get; }
    INurseRepository Nurses { get; }
    IPrescriptionRepository Prescriptions { get; }
    ITreatmentCourseRepository Courses { get; }
    ISessionRepository Sessions { get; }
    IMedicineRepository Medicines { get; }
    IPatientMedicineWalletRepository WalletEntries { get; }
    IMedicineIssueRepository MedicineIssues { get; }
    IServiceTypeRepository ServiceTypes { get; }
    IPaymentRepository Payments { get; }
    IUserRepository Users { get; }
    IRefreshTokenRepository RefreshTokens { get; }
    ITelegramLinkRepository TelegramLinks { get; }
    IOtpCodeRepository OtpCodes { get; }
    IBookingRepository Bookings { get; }
    IEnumStatusRepository EnumStatuses { get; }
    IBookingMedicineRepository BookingMedicines { get; }
    INurseWorkScheduleRepository NurseWorkSchedules { get; }
    INurseLeaveRepository NurseLeaves { get; }
    IBookingPaymentRepository BookingPayments { get; }
    IMedicineBatchRepository MedicineBatches { get; }
    IAuditLogRepository AuditLogs { get; }
    INurseFeedbackRepository NurseFeedbacks { get; }

    /// <summary>
    /// Amalni bitta DB tranzaksiyasi ichida bajaradi: xatolik bo'lsa rollback qilinadi.
    /// Bir nechta SaveChangesAsync orasida yarim holat qolib ketishining oldini oladi.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, CancellationToken ct = default);

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

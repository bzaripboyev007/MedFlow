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

    /// <summary>
    /// Hamshiralar jadvali uchun tranzaksiya darajasidagi qulf (PostgreSQL advisory lock). Faqat
    /// ExecuteInTransactionAsync ichida chaqiriladi: "bo'shmi?" tekshiruvi va yozish orasida boshqa so'rov
    /// shu vaqtni band qilib qo'ya olmaydi (ikki marta bron qilinishining oldini oladi).
    /// </summary>
    Task AcquireScheduleLockAsync(CancellationToken ct = default);

    /// <summary>
    /// Bitta hamshiraning jadvaliga yozish qulfi (bron yaratish). Har xil hamshiralarga bronlar parallel o'tadi,
    /// bitta hamshiraga - navbat bilan. Butun jadval qulfi (<see cref="AcquireScheduleLockAsync"/>, kurslar)
    /// ushlanganda kutadi - kurs bir nechta hamshirani tekshirib tanlaydi.
    /// </summary>
    Task AcquireNurseScheduleLockAsync(int nurseId, CancellationToken ct = default);

    /// <summary>
    /// Bitta yozuv (masalan, bron to'lovi) uchun tranzaksiya qulfi: shu (scope, id) bilan parallel
    /// ishlayotgan ikkinchi so'rov birinchisi tugaguncha kutadi. Faqat ExecuteInTransactionAsync ichida.
    /// </summary>
    Task AcquireRecordLockAsync(string scope, long id, CancellationToken ct = default);

    /// <summary>
    /// Kunlik ishni shu kun uchun "egallaydi": birinchi chaqiruv true, shu kun uchun keyingilari false
    /// (ilova qayta ishga tushsa ham, ikkita nusxa bo'lsa ham). Atomik: INSERT ... ON CONFLICT DO NOTHING.
    /// </summary>
    Task<bool> TryClaimDailyJobAsync(string jobName, DateOnly day, CancellationToken ct = default);

    /// <summary>Anonim yuklangan retsept kalitini "kutilmoqda" deb qayd etadi.</summary>
    Task AddPendingUploadAsync(string storageKey, CancellationToken ct = default);

    /// <summary>Kalitni bir marta "sarflaydi": kutilayotganlar ro'yxatida bo'lsa o'chirib true qaytaradi.</summary>
    Task<bool> ConsumePendingUploadAsync(string storageKey, CancellationToken ct = default);

    /// <summary>Berilgan vaqtdan oldin yuklangan, biriktirilmagan kalitlar.</summary>
    Task<List<string>> ListStalePendingUploadsAsync(DateTimeOffset olderThan, int take, CancellationToken ct = default);

    Task RemovePendingUploadAsync(string storageKey, CancellationToken ct = default);
}

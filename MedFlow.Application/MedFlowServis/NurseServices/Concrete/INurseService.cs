using MedFlow.Application.Common;
using MedFlow.Domain.Enums;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.NurseServices.Concrete;

public interface INurseService : IStatusGeneric
{
    Task<NurseDto?> CreateAsync(CreateNurseRequest request, CancellationToken ct = default);
    Task<NurseDto?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<List<NurseDto>> ListAsync(NurseType? type, Gender? gender, CancellationToken ct = default);
    Task<PagedResultDto<NurseDto>> SortFilterAsync(NurseSortFilterRequest request, CancellationToken ct = default);

    /// <summary>Hamshiraning login hisobi parolini almashtiradi va uning barcha refresh tokenlarini bekor qiladi.</summary>
    Task<bool> ChangePasswordAsync(int nurseId, string newPassword, CancellationToken ct = default);

    /// <summary>Bron sahifasi uchun faol hamshiralar ro'yxati (autentifikatsiyasiz ochiq).</summary>
    Task<List<PublicNurseDto>> ListPublicAsync(NurseType? type, Gender? gender, CancellationToken ct = default);
    Task<NurseDto?> UpdateAsync(int id, UpdateNurseRequest request, CancellationToken ct = default);
    Task<List<BusySlotDto>> GetAvailabilityAsync(int nurseId, DateTime date, CancellationToken ct = default);

    /// <summary>Haftalik ish jadvali va ta'tillar (bugundan keyingilar).</summary>
    Task<NurseScheduleResultDto?> GetScheduleAsync(int nurseId, CancellationToken ct = default);

    /// <summary>Haftalik jadvalni to'liq almashtiradi. Qaytaradi - yangi holat va endi to'g'ri kelmay qolgan tashriflar.</summary>
    Task<NurseScheduleResultDto?> SetScheduleAsync(int nurseId, SetNurseScheduleRequest request, CancellationToken ct = default);

    /// <summary>Ta'til/kasallik qo'shadi. Qaytaradi - shu oraliqqa tushgan faol tashriflar (Conflicts).</summary>
    Task<NurseScheduleResultDto?> AddLeaveAsync(int nurseId, AddNurseLeaveRequest request, CancellationToken ct = default);

    Task<NurseScheduleResultDto?> DeleteLeaveAsync(int leaveId, CancellationToken ct = default);

    /// <summary>Admin uchun: barcha faol hamshiralarning shu kundagi ishi (qabul qilgan bemorlar, ishlagan vaqt).</summary>
    Task<List<NurseTodayStatDto>> GetDayStatsAsync(DateOnly day, CancellationToken ct = default);

    /// <summary>Bron formasi uchun: hamshira shu kuni ishlaydimi va ish vaqti.</summary>
    Task<NurseAvailabilityServices.NurseDayInfo?> GetDayInfoAsync(int nurseId, DateOnly day, CancellationToken ct = default);
}

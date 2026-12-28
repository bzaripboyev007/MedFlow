using MedFlow.Application.Common;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.PatientServices.Concrete;

public interface IPatientService : IStatusGeneric
{
    Task<PatientDto?> CreateAsync(CreatePatientRequest request, CancellationToken ct = default);
    Task<PatientDto?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<List<PatientDto>> ListAsync(long? parentId, CancellationToken ct = default);
    /// <summary>Bazadagi hamma bemor yozuvi (har bir bron alohida qator), yangilari birinchi.</summary>
    Task<List<PatientListDto>> GetListAsync(CancellationToken ct = default);

    Task<PagedResultDto<PatientDto>> SortFilterAsync(PatientSortFilterRequest request, CancellationToken ct = default);
    Task<PatientDto?> UpdateAsync(long id, UpdatePatientRequest request, CancellationToken ct = default);

    /// <summary>Bemorning login hisobi parolini almashtiradi va uning barcha refresh tokenlarini bekor qiladi.</summary>
    Task<bool> ChangePasswordAsync(long patientId, string newPassword, CancellationToken ct = default);

    /// <summary>Resurs darajasidagi RBAC uchun: targetPatientId - callerPatientId'ning o'zimi yoki farzandimi.</summary>
    /// <summary>Akkaunt egasi va unga qo'shilgan oila a'zolari (egasi birinchi).</summary>
    Task<List<FamilyMemberDto>> ListFamilyAsync(long ownerPatientId, CancellationToken ct = default);

    /// <summary>Akkauntga oila a'zosi qo'shadi: telefon egasiniki, kartasi alohida.</summary>
    Task<FamilyMemberDto?> AddFamilyMemberAsync(long ownerPatientId, AddFamilyMemberRequest request, CancellationToken ct = default);

    Task<bool> IsSelfOrChildAsync(long callerPatientId, long targetPatientId, CancellationToken ct = default);

    /// <summary>Hamshira shu bemorga biriktirilganmi (bemorning birorta kursida asosiy hamshira yoki seans hamshirasi).</summary>
    Task<bool> IsAssignedNurseAsync(int nurseId, long patientId, CancellationToken ct = default);
}

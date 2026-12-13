using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.NurseServices;

/// <summary>
/// Hamshira to'liq ko'rinishi (admin uchun). Maydonlar <see cref="Nurse"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="NurseDtoConfig"/> da.
/// </summary>
public class NurseDto : BaseListDto<int>, ILinkToEntity<Nurse>
{
    // Id - BaseListDto'da.
    public string FullName { get; set; } = null!;
    public NurseType Type { get; set; }
    public Gender? Gender { get; set; }
    public string Phone { get; set; } = null!;
    public string Specialization { get; set; } = null!;
    public DateTime ExperienceStartDate { get; set; }
    public int ExperienceYears { get; set; }
    public decimal Rating { get; set; }
    public decimal PricePerVisit { get; set; }

    /// <summary>Modeldan olinmaydi - servis alohida so'rov bilan hisoblaydi.</summary>
    public int CompletedCoursesCount { get; set; }
    public bool IsActive { get; set; }
}

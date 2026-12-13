using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.CourseServices;

/// <summary>
/// Kurslar ro'yxati uchun qisqa ko'rinish. Maydonlar <see cref="TreatmentCourse"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="CourseSummaryDtoConfig"/> da.
/// </summary>
public class CourseSummaryDto : BaseListDto<long>, ILinkToEntity<TreatmentCourse>
{
    // Id - BaseListDto'da.
    public long PatientId { get; set; }
    public string PatientName { get; set; } = null!;
    public int PrimaryNurseId { get; set; }
    public string PrimaryNurseName { get; set; } = null!;
    public int TotalSessions { get; set; }
    public int CompletedSessions { get; set; }
    public CourseStatus Status { get; set; }
    public DateTime StartDate { get; set; }
}

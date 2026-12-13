using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.PrescriptionServices;

/// <summary>
/// Retsept. Maydonlar <see cref="Prescription"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="PrescriptionDtoConfig"/> da.
/// </summary>
public class PrescriptionDto : BaseListDto<long>, ILinkToEntity<Prescription>
{
    // Id - BaseListDto'da.
    public long PatientId { get; set; }
    public string FileUrl { get; set; } = null!;
    public int? VerifiedByNurseId { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

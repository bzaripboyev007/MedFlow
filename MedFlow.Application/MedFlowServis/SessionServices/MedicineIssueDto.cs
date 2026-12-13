using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.SessionServices;

/// <summary>
/// Seansda berilgan dori. Maydonlar <see cref="MedicineIssue"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="MedicineIssueDtoConfig"/> da.
/// </summary>
public class MedicineIssueDto : BaseListDto<long>, ILinkToEntity<MedicineIssue>
{
    // Id - BaseListDto'da.
    public int MedicineId { get; set; }
    public string MedicineName { get; set; } = null!;
    public int Quantity { get; set; }
    public IssueSource Source { get; set; }
    public decimal PriceAtIssue { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
}

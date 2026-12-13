using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.PaymentServices;

/// <summary>
/// To'lov. Maydonlar <see cref="Payment"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="PaymentDtoConfig"/> da.
/// </summary>
public class PaymentDto : BaseListDto<long>, ILinkToEntity<Payment>
{
    // Id - BaseListDto'da.
    public long PatientId { get; set; }
    public long CourseId { get; set; }
    public decimal ServiceAmount { get; set; }
    public decimal MedicineAmount { get; set; }
    public decimal TransportAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public PaymentMethod Method { get; set; }
    public DateTimeOffset PaidAt { get; set; }
}

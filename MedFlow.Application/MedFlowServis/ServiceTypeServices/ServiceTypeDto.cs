using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.ServiceTypeServices;

/// <summary>
/// Xizmat turi. Maydonlar <see cref="ServiceType"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="ServiceTypeDtoConfig"/> da.
/// </summary>
public class ServiceTypeDto : BaseListDto<int>, ILinkToEntity<ServiceType>
{
    // Id - BaseListDto'da.
    public string Name { get; set; } = null!;
    public decimal PricePerSession { get; set; }
    public bool IsActive { get; set; }
}

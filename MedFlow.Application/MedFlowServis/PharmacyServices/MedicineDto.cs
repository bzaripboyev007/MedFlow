using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.PharmacyServices;

/// <summary>
/// Dori. Maydonlar <see cref="Medicine"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="MedicineDtoConfig"/> da.
/// </summary>
public class MedicineDto : BaseListDto<int>, ILinkToEntity<Medicine>
{
    // Id - BaseListDto'da.
    public string Name { get; set; } = null!;
    public string Unit { get; set; } = null!;
    public decimal Price { get; set; }
    public int StockQty { get; set; }
    public int MinStockLevel { get; set; }
    public DateTime ExpiryDate { get; set; }
    public string? ActiveIngredient { get; set; }
    public bool IsLowStock { get; set; }
    public bool IsExpiringSoon { get; set; }
}

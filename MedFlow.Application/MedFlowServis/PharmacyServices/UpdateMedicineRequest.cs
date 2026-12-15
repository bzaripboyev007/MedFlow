namespace MedFlow.Application.MedFlowServis.PharmacyServices;

public class UpdateMedicineRequest
{
    public string Name { get; set; } = null!;
    public string Unit { get; set; } = null!;
    public decimal Price { get; set; }
    public int MinStockLevel { get; set; }
    public DateTime ExpiryDate { get; set; }

    /// <summary>Ta'sir etuvchi modda (ixtiyoriy) - allergiya tekshiruvi uchun.</summary>
    public string? ActiveIngredient { get; set; }
}

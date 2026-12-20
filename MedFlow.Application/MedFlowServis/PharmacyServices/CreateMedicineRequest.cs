using System.ComponentModel.DataAnnotations;
namespace MedFlow.Application.MedFlowServis.PharmacyServices;

public class CreateMedicineRequest
{
    [StringLength(200, ErrorMessage = "Dori nomi 200 belgidan oshmasligi kerak.")]
    public string Name { get; set; } = null!;
    [StringLength(50, ErrorMessage = "O'lchov birligi 50 belgidan oshmasligi kerak.")]
    public string Unit { get; set; } = null!;
    [Range(typeof(decimal), "0", "100000000", ErrorMessage = "Narx 0 dan 100000000 gacha bo'lishi kerak.")]
    public decimal Price { get; set; }
    [Range(0, 1000000, ErrorMessage = "Miqdor 0 dan 1000000 gacha bo'lishi kerak.")]
    public int StockQty { get; set; }
    [Range(0, 1000000, ErrorMessage = "Minimal qoldiq 0 dan 1000000 gacha bo'lishi kerak.")]
    public int MinStockLevel { get; set; }
    public DateTime ExpiryDate { get; set; }

    /// <summary>Ta'sir etuvchi modda (ixtiyoriy) - allergiya tekshiruvi uchun.</summary>
    [StringLength(200, ErrorMessage = "Faol modda 200 belgidan oshmasligi kerak.")]
    public string? ActiveIngredient { get; set; }
}

using System.ComponentModel.DataAnnotations;
namespace MedFlow.Application.MedFlowServis.PharmacyServices;

/// <summary>Omborga kirim - yangi partiya.</summary>
public class StockInRequest
{
    [Range(1, 1000000, ErrorMessage = "Miqdor 1 dan 1000000 gacha bo'lishi kerak.")]
    public int Quantity { get; set; }

    /// <summary>Shu partiyaning yaroqlilik muddati (majburiy - FEFO shunga qarab ishlaydi).</summary>
    public DateTime? ExpiryDate { get; set; }

    /// <summary>Qadoqdagi seriya/partiya raqami (ixtiyoriy).</summary>
    [StringLength(50, ErrorMessage = "Partiya raqami 50 belgidan oshmasligi kerak.")]
    public string? BatchNo { get; set; }

    /// <summary>Bir donaning xarid narxi (ixtiyoriy, foyda hisobi uchun).</summary>
    [Range(typeof(decimal), "0", "100000000", ErrorMessage = "Xarid narxi 0 dan 100000000 gacha bo'lishi kerak.")]
    public decimal PurchasePrice { get; set; }
}

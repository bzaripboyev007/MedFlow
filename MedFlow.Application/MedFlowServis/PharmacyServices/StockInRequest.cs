namespace MedFlow.Application.MedFlowServis.PharmacyServices;

/// <summary>Omborga kirim - yangi partiya.</summary>
public class StockInRequest
{
    public int Quantity { get; set; }

    /// <summary>Shu partiyaning yaroqlilik muddati (majburiy - FEFO shunga qarab ishlaydi).</summary>
    public DateTime? ExpiryDate { get; set; }

    /// <summary>Qadoqdagi seriya/partiya raqami (ixtiyoriy).</summary>
    public string? BatchNo { get; set; }

    /// <summary>Bir donaning xarid narxi (ixtiyoriy, foyda hisobi uchun).</summary>
    public decimal PurchasePrice { get; set; }
}

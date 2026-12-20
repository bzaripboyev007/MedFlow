using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.WalletServices;

public class PurchaseWalletRequest
{
    public int MedicineId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 1000, ErrorMessage = "Miqdor 1 dan 1000 gacha bo'lishi kerak.")]
    public int Quantity { get; set; }
    public WalletSource Source { get; set; }
}

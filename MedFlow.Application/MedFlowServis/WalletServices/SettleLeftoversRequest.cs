using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.WalletServices;

/// <summary>Kurs tugagach shkafdagi qoldiq: omborga qaytarish (1) yoki bemorga berish (2).</summary>
public class SettleLeftoversRequest
{
    public WalletLeftoverAction Action { get; set; }
}

using MedFlow.Domain.Enums;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.WalletServices.Concrete;

public interface IWalletService : IStatusGeneric
{
    Task<WalletEntryDto?> PurchaseAsync(long patientId, PurchaseWalletRequest request, CancellationToken ct = default);
    Task<List<WalletEntryDto>> GetWalletAsync(long patientId, CancellationToken ct = default);

    /// <summary>
    /// Kurs yakunlangan/bekor qilinganda bemor shkafida qolgan (dorixonadan olingan) dorini hal qiladi:
    /// omborga qaytaradi yoki bemorga beradi (narxi kurs to'loviga qo'shiladi).
    /// </summary>
    Task<List<WalletEntryDto>?> SettleLeftoversAsync(long courseId, WalletLeftoverAction action, CancellationToken ct = default);
}

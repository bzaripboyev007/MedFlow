using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.WalletServices;

/// <summary>
/// Bemor shkafidagi dori. Maydonlar <see cref="PatientMedicineWallet"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="WalletEntryDtoConfig"/> da.
/// </summary>
public class WalletEntryDto : BaseListDto<long>, ILinkToEntity<PatientMedicineWallet>
{
    // Id - BaseListDto'da.
    public int MedicineId { get; set; }
    public string MedicineName { get; set; } = null!;
    public int PurchasedQty { get; set; }
    public int RemainingQty { get; set; }
    public WalletSource Source { get; set; }
    public DateTimeOffset PurchasedAt { get; set; }

    /// <summary>Kurs tugagach qoldiq bilan nima qilingan (null - hal qilinmagan).</summary>
    public WalletLeftoverAction? SettleAction { get; set; }
    public int SettledQty { get; set; }
    public long? SettledCourseId { get; set; }
    public DateTimeOffset? SettledAt { get; set; }
}

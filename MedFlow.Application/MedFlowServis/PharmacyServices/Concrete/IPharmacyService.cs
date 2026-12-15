using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.PharmacyServices.Concrete;

public interface IPharmacyService : IStatusGeneric
{
    Task<MedicineDto?> CreateAsync(CreateMedicineRequest request, CancellationToken ct = default);
    Task<MedicineDto?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<List<MedicineDto>> ListAsync(CancellationToken ct = default);
    Task<MedicineDto?> UpdateAsync(int id, UpdateMedicineRequest request, CancellationToken ct = default);
    /// <summary>Kirim - yangi partiya (muddati, seriya raqami, xarid narxi bilan).</summary>
    Task<MedicineDto?> StockInAsync(int id, StockInRequest request, CancellationToken ct = default);

    /// <summary>Dori partiyalari: qoldig'i borlari FEFO tartibida, keyin tugaganlari.</summary>
    Task<List<MedicineBatchDto>?> ListBatchesAsync(int medicineId, CancellationToken ct = default);

    /// <summary>Muddati o'tgan, lekin qoldig'i bor partiyalar - hisobdan chiqarish uchun.</summary>
    Task<List<MedicineBatchDto>> ListExpiredBatchesAsync(CancellationToken ct = default);

    /// <summary>Muddati o'tgan partiyani hisobdan chiqarish.</summary>
    Task<MedicineBatchDto?> WriteOffAsync(long batchId, CancellationToken ct = default);
    Task<List<MedicineDto>> GetAlertsAsync(CancellationToken ct = default);
}

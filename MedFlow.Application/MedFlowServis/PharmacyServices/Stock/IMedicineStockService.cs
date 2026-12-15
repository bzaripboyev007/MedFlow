using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.PharmacyServices.Stock;

/// <summary>Partiyadan olingan miqdor (bitta berish bir nechta partiyaga bo'linishi mumkin).</summary>
public sealed record BatchTake(long BatchId, int Quantity);

/// <summary>
/// Ombor qoldig'ini o'zgartirishning yagona yo'li - partiyalar (MedicineBatch) orqali.
/// Hech biri SaveChanges chaqirmaydi: chaqiruvchi o'z yozuvlari bilan birga bitta tranzaksiyada saqlaydi.
/// Har amaldan keyin Medicine.StockQty va Medicine.ExpiryDate partiyalardan qayta hisoblanadi.
/// </summary>
public interface IMedicineStockService
{
    /// <summary>Muddati o'tmagan qoldiq (berish mumkin bo'lgan miqdor).</summary>
    Task<int> GetUsableQtyAsync(int medicineId, CancellationToken ct = default);

    /// <summary>
    /// FEFO bo'yicha ombordan oladi: eng yaqin muddatli, lekin hali o'tmagan partiyadan boshlab.
    /// Yetmasa - null (hech narsa o'zgarmaydi).
    /// </summary>
    Task<List<BatchTake>?> TakeAsync(Medicine medicine, int quantity, CancellationToken ct = default);

    /// <summary>
    /// Dorini omborga qaytaradi: o'zi olingan partiyaga (batchId), u bo'lmasa - eng kech muddatli partiyaga.
    /// Partiya umuman bo'lmasa - yangi "qaytarilgan" partiya yaratiladi.
    /// </summary>
    Task ReturnAsync(Medicine medicine, long? batchId, int quantity, CancellationToken ct = default);

    /// <summary>Yangi kirim (partiya).</summary>
    Task<MedicineBatch> ReceiveAsync(Medicine medicine, int quantity, DateTime expiryDate, string? batchNo, decimal purchasePrice, CancellationToken ct = default);

    /// <summary>Partiya qoldig'ini hisobdan chiqarish (muddati o'tgan). Qaytaradi - chiqarilgan miqdor.</summary>
    Task<int> WriteOffAsync(MedicineBatch batch, CancellationToken ct = default);
}

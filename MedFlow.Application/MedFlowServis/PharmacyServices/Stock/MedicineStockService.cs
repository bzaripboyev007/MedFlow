using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Application.MedFlowServis.PharmacyServices.Stock;

public class MedicineStockService : IMedicineStockService
{
    private readonly IUnitOfWork _uow;

    public MedicineStockService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    private static DateTime Today => ClinicClock.Today.ToDateTime(TimeOnly.MinValue);

    public async Task<int> GetUsableQtyAsync(int medicineId, CancellationToken ct = default)
    {
        var today = Today;
        return await _uow.MedicineBatches.Query()
            .Where(b => b.MedicineId == medicineId && b.RemainingQty > 0 && b.ExpiryDate >= today)
            .SumAsync(b => b.RemainingQty, ct);
    }

    public async Task<List<BatchTake>?> TakeAsync(Medicine medicine, int quantity, CancellationToken ct = default)
    {
        var batches = await LoadActiveBatchesAsync(medicine.Id, ct);
        var today = Today;

        // FEFO: First Expired, First Out - muddati yaqini birinchi, bir xil muddatda eski kirim birinchi
        var usable = batches
            .Where(b => b.RemainingQty > 0 && b.ExpiryDate.Date >= today)
            .OrderBy(b => b.ExpiryDate)
            .ThenBy(b => b.ReceivedAt)
            .ThenBy(b => b.Id)
            .ToList();

        if (usable.Sum(b => b.RemainingQty) < quantity)
        {
            return null;
        }

        var takes = new List<BatchTake>();
        var left = quantity;
        foreach (var batch in usable)
        {
            if (left <= 0) break;
            var take = Math.Min(batch.RemainingQty, left);
            batch.RemainingQty -= take;
            left -= take;
            _uow.MedicineBatches.Update(batch);
            takes.Add(new BatchTake(batch.Id, take));
        }

        Recalculate(medicine, batches);
        return takes;
    }

    public async Task ReturnAsync(Medicine medicine, long? batchId, int quantity, CancellationToken ct = default)
    {
        if (quantity <= 0) return;

        var batches = await LoadBatchesAsync(medicine.Id, ct);
        var target = batches.FirstOrDefault(b => b.Id == batchId)
                     ?? batches.OrderByDescending(b => b.ExpiryDate).ThenByDescending(b => b.ReceivedAt).FirstOrDefault();

        if (target is null)
        {
            // Partiyalar joriy qilinishidan oldin berilgan dori qaytmoqda va partiya yo'q
            target = NewBatch(medicine.Id, quantity, medicine.ExpiryDate, "QAYTARILGAN", 0m);
            target.RemainingQty = 0;
            await _uow.MedicineBatches.AddAsync(target, ct);
            batches.Add(target);
        }
        else
        {
            _uow.MedicineBatches.Update(target);
        }

        target.RemainingQty += quantity;
        Recalculate(medicine, batches);
    }

    public async Task<MedicineBatch> ReceiveAsync(Medicine medicine, int quantity, DateTime expiryDate, string? batchNo, decimal purchasePrice, CancellationToken ct = default)
    {
        var batches = await LoadActiveBatchesAsync(medicine.Id, ct);
        var batch = NewBatch(medicine.Id, quantity, expiryDate, batchNo, purchasePrice);
        await _uow.MedicineBatches.AddAsync(batch, ct);
        batches.Add(batch);

        Recalculate(medicine, batches);
        return batch;
    }

    public async Task<int> WriteOffAsync(MedicineBatch batch, CancellationToken ct = default)
    {
        var medicine = await _uow.Medicines.GetByIdAsync(batch.MedicineId, ct)
                       ?? throw new InvalidOperationException($"Medicine {batch.MedicineId} not found.");
        var batches = await LoadActiveBatchesAsync(batch.MedicineId, ct, includeBatchId: batch.Id);
        var tracked = batches.First(b => b.Id == batch.Id);

        var qty = tracked.RemainingQty;
        tracked.WrittenOffQty += qty;
        tracked.RemainingQty = 0;
        tracked.WrittenOffAt = DateTimeOffset.UtcNow;
        _uow.MedicineBatches.Update(tracked);

        Recalculate(medicine, batches);
        return qty;
    }

    /// <summary>Barcha partiyalar (tarix bilan) - faqat qaytarishda kerak: dori o'zi olingan (bo'shagan) partiyaga qaytadi.</summary>
    private Task<List<MedicineBatch>> LoadBatchesAsync(int medicineId, CancellationToken ct) =>
        _uow.MedicineBatches.Query().Where(b => b.MedicineId == medicineId).ToListAsync(ct);

    /// <summary>
    /// Faqat qoldig'i bor partiyalar (+ kerak bo'lsa bitta aniq partiya). Berish/kirim/hisobdan chiqarishda
    /// bo'shagan eski partiyalar kerak emas - yillar o'tib ular yuzlab bo'lib, har amalni sekinlashtirardi.
    /// Qoldiq (StockQty) baribir to'g'ri: bo'sh partiyalar yig'indiga 0 qo'shadi.
    /// </summary>
    private Task<List<MedicineBatch>> LoadActiveBatchesAsync(int medicineId, CancellationToken ct, long? includeBatchId = null) =>
        _uow.MedicineBatches.Query()
            .Where(b => b.MedicineId == medicineId && (b.RemainingQty > 0 || b.Id == includeBatchId))
            .ToListAsync(ct);

    private static MedicineBatch NewBatch(int medicineId, int quantity, DateTime expiryDate, string? batchNo, decimal purchasePrice) => new()
    {
        MedicineId = medicineId,
        BatchNo = string.IsNullOrWhiteSpace(batchNo) ? null : batchNo.Trim(),
        ExpiryDate = DateTime.SpecifyKind(expiryDate.Date, DateTimeKind.Unspecified),
        ReceivedQty = quantity,
        RemainingQty = quantity,
        PurchasePrice = purchasePrice,
        ReceivedAt = DateTimeOffset.UtcNow
    };

    /// <summary>
    /// Dori kartasidagi qiymatlar partiyalardan: qoldiq - barcha partiyalar yig'indisi (muddati o'tgani ham,
    /// u hisobdan chiqarilguncha javonda turadi), muddat - qoldig'i bor partiyalarning eng yaqini.
    /// </summary>
    private void Recalculate(Medicine medicine, List<MedicineBatch> batches)
    {
        medicine.StockQty = batches.Sum(b => b.RemainingQty);

        var withStock = batches.Where(b => b.RemainingQty > 0).ToList();
        if (withStock.Count > 0)
        {
            medicine.ExpiryDate = withStock.Min(b => b.ExpiryDate);
        }
        else if (batches.Count > 0)
        {
            // Qoldiq qolmadi: kartada oxirgi ko'rilgan partiyaning muddati qoladi
            medicine.ExpiryDate = batches.Max(b => b.ExpiryDate);
        }

        _uow.Medicines.Update(medicine);
    }
}

using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.PharmacyServices.Concrete;

public class PharmacyService : StatusGenericHandler, IPharmacyService
{
    private readonly IUnitOfWork _uow;
    private readonly IMedicineStockService _stock;

    public PharmacyService(IUnitOfWork uow, IMedicineStockService stock)
    {
        _uow = uow;
        _stock = stock;
    }

    public async Task<MedicineDto?> CreateAsync(CreateMedicineRequest request, CancellationToken ct = default)
    {
        if (!IsValidMedicine(request.Name, request.Price, request.MinStockLevel))
        {
            return null;
        }

        if (request.StockQty < 0)
        {
            AddError("Boshlang'ich qoldiq manfiy bo'lishi mumkin emas.");
            return null;
        }

        var name = request.Name.Trim();
        if (await _uow.Medicines.Query().AnyAsync(m => m.Name.ToLower() == name.ToLower(), ct))
        {
            AddError($"\"{name}\" omborda allaqachon bor - yangi kelganini \"Kirim\" orqali qo'shing.");
            return null;
        }

        var medicine = new Medicine
        {
            Name = name,
            Unit = string.IsNullOrWhiteSpace(request.Unit) ? "dona" : request.Unit.Trim(),
            Price = request.Price,
            StockQty = 0,
            MinStockLevel = request.MinStockLevel,
            ExpiryDate = request.ExpiryDate,
            ActiveIngredient = CleanIngredient(request.ActiveIngredient)
        };

        await _uow.Medicines.AddAsync(medicine, ct);
        await _uow.SaveChangesAsync(ct);

        // Boshlang'ich qoldiq - birinchi partiya (qoldiq faqat partiyalar orqali o'zgaradi)
        if (request.StockQty > 0)
        {
            await _stock.ReceiveAsync(medicine, request.StockQty, request.ExpiryDate, null, 0m, ct);
            await _uow.SaveChangesAsync(ct);
        }

        return EntityProjection<Medicine, MedicineDto>.Map(medicine);
    }

    public async Task<MedicineDto?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var medicine = await _uow.Medicines.GetByIdAsync(id, ct);
        if (medicine is null)
        {
            AddError($"{nameof(Medicine)} (Id={id}) topilmadi.");
            return null;
        }

        return EntityProjection<Medicine, MedicineDto>.Map(medicine);
    }

    public async Task<List<MedicineDto>> ListAsync(CancellationToken ct = default)
    {
        return await _uow.Medicines.Query()
            .OrderBy(m => m.Name)
            .ProjectTo<MedicineDto>()
            .ToListAsync(ct);
    }

    public async Task<MedicineDto?> UpdateAsync(int id, UpdateMedicineRequest request, CancellationToken ct = default)
    {
        if (request.Price < 0 || request.MinStockLevel < 0)
        {
            AddError("Narx va minimal qoldiq manfiy bo'lishi mumkin emas.");
            return null;
        }

        var medicine = await _uow.Medicines.GetByIdAsync(id, ct);
        if (medicine is null)
        {
            AddError($"{nameof(Medicine)} (Id={id}) topilmadi.");
            return null;
        }

        if (!IsValidMedicine(request.Name, request.Price, request.MinStockLevel))
        {
            return null;
        }

        // Nomni boshqa mavjud dori nomiga o'zgartirib bo'lmaydi (bazada ham unikal indeks bor)
        var newName = request.Name.Trim();
        if (await _uow.Medicines.Query().AnyAsync(m => m.Id != id && m.Name.Trim().ToLower() == newName.ToLower(), ct))
        {
            AddError($"\"{newName}\" nomli dori allaqachon bor.");
            return null;
        }

        medicine.Name = newName;
        medicine.Unit = string.IsNullOrWhiteSpace(request.Unit) ? "dona" : request.Unit.Trim();
        medicine.ActiveIngredient = CleanIngredient(request.ActiveIngredient);
        medicine.Price = request.Price;
        medicine.MinStockLevel = request.MinStockLevel;
        // Muddat endi partiyalardan hisoblanadi; faqat partiyasi yo'q (bo'sh) dori uchun qo'lda o'zgaradi
        if (!await _uow.MedicineBatches.Query().AnyAsync(b => b.MedicineId == id, ct))
        {
            medicine.ExpiryDate = request.ExpiryDate;
        }

        _uow.Medicines.Update(medicine);
        await _uow.SaveChangesAsync(ct);

        return EntityProjection<Medicine, MedicineDto>.Map(medicine);
    }

    public async Task<MedicineDto?> StockInAsync(int id, StockInRequest request, CancellationToken ct = default)
    {
        if (request.Quantity <= 0)
        {
            AddError("Miqdor 0 dan katta bo'lishi kerak.");
            return null;
        }

        if (request.ExpiryDate is not { } expiry)
        {
            AddError("Partiyaning yaroqlilik muddatini kiriting.");
            return null;
        }

        if (expiry.Date < ClinicClock.Today.ToDateTime(TimeOnly.MinValue))
        {
            AddError("Muddati o'tgan partiyani omborga qabul qilib bo'lmaydi.");
            return null;
        }

        if (request.PurchasePrice < 0)
        {
            AddError("Xarid narxi manfiy bo'lishi mumkin emas.");
            return null;
        }

        var medicine = await _uow.Medicines.GetByIdAsync(id, ct);
        if (medicine is null)
        {
            AddError($"{nameof(Medicine)} (Id={id}) topilmadi.");
            return null;
        }

        await _stock.ReceiveAsync(medicine, request.Quantity, expiry, request.BatchNo, request.PurchasePrice, ct);
        await _uow.SaveChangesAsync(ct);

        return EntityProjection<Medicine, MedicineDto>.Map(medicine);
    }

    public async Task<List<MedicineBatchDto>?> ListBatchesAsync(int medicineId, CancellationToken ct = default)
    {
        if (!await _uow.Medicines.Query().AnyAsync(m => m.Id == medicineId, ct))
        {
            AddError($"{nameof(Medicine)} (Id={medicineId}) topilmadi.");
            return null;
        }

        // Qoldig'i bor partiyalar FEFO tartibida, keyin tugaganlari (tarix)
        return (await BatchQuery()
                .Where(b => b.MedicineId == medicineId)
                .ToListAsync(ct))
            .Select(ToBatchDto)
            .OrderByDescending(b => b.RemainingQty > 0)
            .ThenBy(b => b.ExpiryDate, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<List<MedicineBatchDto>> ListExpiredBatchesAsync(CancellationToken ct = default)
    {
        var today = ClinicClock.Today.ToDateTime(TimeOnly.MinValue);
        return (await BatchQuery()
                .Where(b => b.RemainingQty > 0 && b.ExpiryDate < today)
                .OrderBy(b => b.ExpiryDate)
                .ToListAsync(ct))
            .Select(ToBatchDto)
            .ToList();
    }

    public async Task<MedicineBatchDto?> WriteOffAsync(long batchId, CancellationToken ct = default)
    {
        var batch = await _uow.MedicineBatches.GetByIdAsync(batchId, ct);
        if (batch is null)
        {
            AddError($"Partiya (Id={batchId}) topilmadi.");
            return null;
        }

        if (batch.RemainingQty == 0)
        {
            AddError("Bu partiyada qoldiq yo'q.");
            return null;
        }

        if (batch.ExpiryDate.Date >= ClinicClock.Today.ToDateTime(TimeOnly.MinValue))
        {
            AddError("Faqat muddati o'tgan partiya hisobdan chiqariladi.");
            return null;
        }

        await _stock.WriteOffAsync(batch, ct);
        await _uow.SaveChangesAsync(ct);

        var saved = await BatchQuery().FirstAsync(b => b.Id == batchId, ct);
        return ToBatchDto(saved);
    }

    private IQueryable<MedicineBatch> BatchQuery() =>
        _uow.MedicineBatches.Query().Include(b => b.Medicine);

    private static MedicineBatchDto ToBatchDto(MedicineBatch b)
    {
        var today = ClinicClock.Today.ToDateTime(TimeOnly.MinValue);
        return new MedicineBatchDto
        {
            Id = b.Id,
            MedicineId = b.MedicineId,
            MedicineName = b.Medicine?.Name ?? string.Empty,
            BatchNo = b.BatchNo,
            ExpiryDate = b.ExpiryDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ReceivedQty = b.ReceivedQty,
            RemainingQty = b.RemainingQty,
            PurchasePrice = b.PurchasePrice,
            ReceivedAt = b.ReceivedAt,
            IsExpired = b.ExpiryDate.Date < today,
            IsExpiringSoon = b.ExpiryDate.Date < today.AddDays(SchedulingConstants.ExpirySoonThresholdDays),
            WrittenOffQty = b.WrittenOffQty,
            WrittenOffAt = b.WrittenOffAt
        };
    }

    public async Task<List<MedicineDto>> GetAlertsAsync(CancellationToken ct = default)
    {
        var expiryThreshold = MedicineDtoConfig.ExpirySoonThreshold;
        // Kam qoldiq - berish mumkin bo'lgan (muddati o'tmagan) qoldiq bo'yicha
        var today = ClinicClock.Today.ToDateTime(TimeOnly.MinValue);
        var batches = _uow.MedicineBatches.Query();

        return await _uow.Medicines.Query()
            .Where(m => (batches.Where(b => b.MedicineId == m.Id && b.RemainingQty > 0 && b.ExpiryDate >= today)
                             .Sum(b => (int?)b.RemainingQty) ?? 0) <= m.MinStockLevel
                        || m.ExpiryDate <= expiryThreshold)
            .OrderBy(m => m.Name)
            .ProjectTo<MedicineDto>()
            .ToListAsync(ct);
    }

    private bool IsValidMedicine(string? name, decimal price, int minStockLevel)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            AddError("Dori nomini kiriting.");
            return false;
        }

        if (price <= 0)
        {
            AddError("Narx 0 dan katta bo'lishi kerak.");
            return false;
        }

        if (minStockLevel < 0)
        {
            AddError("Minimal qoldiq manfiy bo'lishi mumkin emas.");
            return false;
        }

        return true;
    }

    private static string? CleanIngredient(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.Length > 200 ? v[..200] : v;
    }
}

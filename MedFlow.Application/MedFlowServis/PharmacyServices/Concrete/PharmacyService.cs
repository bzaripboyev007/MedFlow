using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.PharmacyServices.Concrete;

public class PharmacyService : StatusGenericHandler, IPharmacyService
{
    private readonly IUnitOfWork _uow;

    public PharmacyService(IUnitOfWork uow)
    {
        _uow = uow;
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
            StockQty = request.StockQty,
            MinStockLevel = request.MinStockLevel,
            ExpiryDate = request.ExpiryDate
        };

        await _uow.Medicines.AddAsync(medicine, ct);
        await _uow.SaveChangesAsync(ct);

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

        medicine.Name = request.Name.Trim();
        medicine.Unit = string.IsNullOrWhiteSpace(request.Unit) ? "dona" : request.Unit.Trim();
        medicine.Price = request.Price;
        medicine.MinStockLevel = request.MinStockLevel;
        medicine.ExpiryDate = request.ExpiryDate;

        _uow.Medicines.Update(medicine);
        await _uow.SaveChangesAsync(ct);

        return EntityProjection<Medicine, MedicineDto>.Map(medicine);
    }

    public async Task<MedicineDto?> StockInAsync(int id, int quantity, CancellationToken ct = default)
    {
        if (quantity <= 0)
        {
            AddError("Miqdor 0 dan katta bo'lishi kerak.");
            return null;
        }

        var medicine = await _uow.Medicines.GetByIdAsync(id, ct);
        if (medicine is null)
        {
            AddError($"{nameof(Medicine)} (Id={id}) topilmadi.");
            return null;
        }

        medicine.StockQty += quantity;

        _uow.Medicines.Update(medicine);
        await _uow.SaveChangesAsync(ct);

        return EntityProjection<Medicine, MedicineDto>.Map(medicine);
    }

    public async Task<List<MedicineDto>> GetAlertsAsync(CancellationToken ct = default)
    {
        var expiryThreshold = MedicineDtoConfig.ExpirySoonThreshold;

        return await _uow.Medicines.Query()
            .Where(m => m.StockQty <= m.MinStockLevel || m.ExpiryDate <= expiryThreshold)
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
}

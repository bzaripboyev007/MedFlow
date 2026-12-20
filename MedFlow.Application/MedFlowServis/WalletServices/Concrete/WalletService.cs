using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.WalletServices.Concrete;

public class WalletService : StatusGenericHandler, IWalletService
{
    private readonly IUnitOfWork _uow;
    private readonly IMedicineStockService _stock;

    public WalletService(IUnitOfWork uow, IMedicineStockService stock)
    {
        _uow = uow;
        _stock = stock;
    }

    public async Task<WalletEntryDto?> PurchaseAsync(long patientId, PurchaseWalletRequest request, CancellationToken ct = default)
    {
        if (request.Quantity <= 0)
        {
            AddError("Miqdor 0 dan katta bo'lishi kerak.");
            return null;
        }

        if (await _uow.Patients.GetByIdAsync(patientId, ct) is null)
        {
            AddError($"{nameof(Patient)} (Id={patientId}) topilmadi.");
            return null;
        }

        var medicine = await _uow.Medicines.GetByIdAsync(request.MedicineId, ct);
        if (medicine is null)
        {
            AddError($"{nameof(Medicine)} (Id={request.MedicineId}) topilmadi.");
            return null;
        }

        if (!Enum.IsDefined(request.Source))
        {
            AddError("Manba noto'g'ri.");
            return null;
        }

        // Dorixonadan - FEFO bo'yicha partiyalardan; har partiya shkafda alohida yozuv (qaytarilsa o'z partiyasiga)
        var parts = new List<(long? BatchId, int Qty)>();
        if (request.Source == WalletSource.Pharmacy)
        {
            var takes = await _stock.TakeAsync(medicine, request.Quantity, ct);
            if (takes is null)
            {
                AddError("Omborda muddati o'tmagan yetarli dori qoldig'i yo'q.");
                return null;
            }

            parts.AddRange(takes.Select(t => ((long?)t.BatchId, t.Quantity)));
        }
        else
        {
            parts.Add((null, request.Quantity));
        }

        var now = DateTimeOffset.UtcNow;
        var entries = parts.Select(p => new PatientMedicineWallet
        {
            PatientId = patientId,
            MedicineId = medicine.Id,
            BatchId = p.BatchId,
            PurchasedQty = p.Qty,
            RemainingQty = p.Qty,
            Source = request.Source,
            UnitPrice = request.Source == WalletSource.Pharmacy ? medicine.Price : null,
            PurchasedAt = now
        }).ToList();

        foreach (var e in entries)
        {
            await _uow.WalletEntries.AddAsync(e, ct);
        }

        await _uow.SaveChangesAsync(ct);

        // Javob - umumiy xarid (bir nechta partiyaga bo'lingan bo'lsa ham bitta qator ko'rinishida)
        var entry = entries[0];
        if (entries.Count > 1)
        {
            entry = new PatientMedicineWallet
            {
                Id = entries[0].Id,
                PatientId = patientId,
                MedicineId = medicine.Id,
                PurchasedQty = request.Quantity,
                RemainingQty = request.Quantity,
                Source = request.Source,
                PurchasedAt = now
            };
        }

        var dto = EntityProjection<PatientMedicineWallet, WalletEntryDto>.Map(entry);
        dto.MedicineName = medicine.Name;
        return dto;
    }

    public async Task<List<WalletEntryDto>> GetWalletAsync(long patientId, CancellationToken ct = default)
    {
        return await _uow.WalletEntries.Query()
            .Where(w => w.PatientId == patientId)
            .OrderBy(w => w.PurchasedAt)
            .ProjectTo<WalletEntryDto>()
            .ToListAsync(ct);
    }

    public async Task<List<WalletEntryDto>?> SettleLeftoversAsync(long courseId, WalletLeftoverAction action, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(action))
        {
            AddError("Amal noto'g'ri: 1 - omborga qaytarish, 2 - bemorga berish.");
            return null;
        }

        var course = await _uow.Courses.GetByIdAsync(courseId, ct);
        if (course is null)
        {
            AddError($"{nameof(TreatmentCourse)} (Id={courseId}) topilmadi.");
            return null;
        }

        if (course.Status is not (CourseStatus.Done or CourseStatus.Cancelled))
        {
            AddError("Qoldiq faqat yakunlangan yoki bekor qilingan kurs uchun hal qilinadi.");
            return null;
        }

        // Shkaf kursga emas, bemorga bog'langan: boshqa ochiq kursi bo'lsa, qoldiq o'sha kursda ishlatiladi.
        if (await HasOtherOpenCourseAsync(course.PatientId, courseId, ct))
        {
            AddError("Bemorning boshqa faol kursi bor - shkafdagi dori o'sha kursda ishlatiladi. Qoldiqni oxirgi kurs tugagach hal qiling.");
            return null;
        }

        var leftovers = await _uow.WalletEntries.Query()
            .Include(w => w.Medicine)
            .Where(w => w.PatientId == course.PatientId
                        && w.Source == WalletSource.Pharmacy
                        && w.RemainingQty > 0)
            .ToListAsync(ct);

        if (leftovers.Count == 0)
        {
            AddError("Bemor shkafida hal qilinadigan qoldiq dori yo'q.");
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var entry in leftovers)
        {
            if (action == WalletLeftoverAction.ReturnToStock)
            {
                // O'zi olingan partiyaga qaytadi (muddati to'g'ri qoladi)
                await _stock.ReturnAsync(entry.Medicine, entry.BatchId, entry.RemainingQty, ct);
            }
            else
            {
                // Narx shu paytda qotiriladi - keyin dori narxi o'zgarsa ham to'lov o'zgarmaydi
                entry.SettledUnitPrice = entry.Medicine.Price;
            }

            entry.SettledCourseId = courseId;
            entry.SettleAction = action;
            entry.SettledQty = entry.RemainingQty;
            entry.SettledAt = now;
            entry.RemainingQty = 0;
            _uow.WalletEntries.Update(entry);
        }

        // Ombor va shkaf (xmin) bir vaqtda o'zgarsa - DbUpdateConcurrencyException -> 409 (middleware)
        await _uow.SaveChangesAsync(ct);

        return leftovers
            .Select(e =>
            {
                var dto = EntityProjection<PatientMedicineWallet, WalletEntryDto>.Map(e);
                dto.MedicineName = e.Medicine.Name;
                return dto;
            })
            .ToList();
    }

    private Task<bool> HasOtherOpenCourseAsync(long patientId, long courseId, CancellationToken ct)
    {
        return _uow.Courses.Query()
            .AnyAsync(c => c.PatientId == patientId
                           && c.Id != courseId
                           && (c.Status == CourseStatus.Pending || c.Status == CourseStatus.Active || c.Status == CourseStatus.Paused), ct);
    }
}

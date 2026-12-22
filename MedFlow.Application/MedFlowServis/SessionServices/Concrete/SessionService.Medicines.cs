using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.SessionServices.Concrete;

/// <summary>Seansda dori berish (hamyon, ombor, tashqi).</summary>
public partial class SessionService
{
    public async Task<List<MedicineIssueDto>> IssueMedicineAsync(long sessionId, int medicineId, int quantity, bool allergyAcknowledged = false, CancellationToken ct = default)
    {
        if (quantity <= 0)
        {
            AddError("Miqdor 0 dan katta bo'lishi kerak.");
            return new List<MedicineIssueDto>();
        }

        var session = await LoadSessionAsync(sessionId, ct);
        if (session is null)
        {
            AddError($"{nameof(Session)} (Id={sessionId}) topilmadi.");
            return new List<MedicineIssueDto>();
        }

        var medicine = await _uow.Medicines.GetByIdAsync(medicineId, ct);
        if (medicine is null)
        {
            AddError($"{nameof(Medicine)} (Id={medicineId}) topilmadi.");
            return new List<MedicineIssueDto>();
        }

        // Dori faqat hamshira bemor oldida bo'lgan (yoki o'sha seans yakunlangan) paytda yoziladi.
        if (session.Status is not (SessionStatus.Arrived or SessionStatus.InProgress or SessionStatus.Done))
        {
            AddError($"Seans '{session.Status}' holatida - dori faqat 'Keldim' bosilgan yoki yakunlangan seansga yoziladi.");
            return new List<MedicineIssueDto>();
        }

        // Kurs yopilgan yoki to'lovi yozilgan bo'lsa, yangi dori hech qachon hisobga tushmay qolardi.
        if (session.Course.Status is CourseStatus.Done or CourseStatus.Cancelled
            || await _uow.Payments.Query().AnyAsync(p => p.CourseId == session.CourseId, ct))
        {
            AddError("Kurs yopilgan yoki uning to'lovi allaqachon yozilgan - endi dori biriktirib bo'lmaydi.");
            return new List<MedicineIssueDto>();
        }

        var patientId = session.Course.PatientId;

        // Allergiya: ogohlantirish + tasdiq (avtomatik taqiq emas - matnli moslik 100% ishonchli emas)
        if (!allergyAcknowledged)
        {
            var allergies = await _uow.Patients.Query()
                .Where(p => p.Id == patientId)
                .Select(p => p.Allergies)
                .FirstOrDefaultAsync(ct);
            if (AllergyMatcher.FindConflict(allergies, medicine.Name, medicine.ActiveIngredient) is not null)
            {
                AddError($"{AllergyMatcher.ErrorPrefix} bemor kartasida \"{allergies!.Trim()}\" qayd etilgan - \"{medicine.Name}\" mos kelishi mumkin. " +
                         "Shifokor ko'rsatmasini tekshiring.");
                return new List<MedicineIssueDto>();
            }
        }

        var walletEntries = await _uow.WalletEntries.Query()
            .Where(w => w.PatientId == patientId && w.MedicineId == medicineId && w.RemainingQty > 0)
            .OrderBy(w => w.PurchasedAt)
            .ToListAsync(ct);

        // Avval yetarliligini tekshiramiz, keyin o'zgartiramiz: aks holda shkaf qoldig'i kamaytirilib,
        // ombor yetmay qolganda xatolik qaytarilardi.
        var fromPharmacy = Math.Max(0, quantity - walletEntries.Sum(w => w.RemainingQty));
        // Ombordan faqat muddati o'tmagan partiyalar hisoblanadi (FEFO)
        if (fromPharmacy > 0 && fromPharmacy > await _stock.GetUsableQtyAsync(medicineId, ct))
        {
            AddError("Bemor shkafida yetarli dori yo'q va omborda ham muddati o'tmagan yetarli qoldiq yo'q.");
            return new List<MedicineIssueDto>();
        }

        var remaining = quantity;
        var paidFromWallet = 0;   // dorixonadan shkafga olingan - xaridda to'lov yozilmagan, shu yerda hisoblanadi
        var paidFromWalletAmount = 0m;
        var freeFromWallet = 0;   // bemor o'zi olib kelgan (External) - narxi 0
        foreach (var entry in walletEntries)
        {
            if (remaining <= 0) break;
            var take = Math.Min(entry.RemainingQty, remaining);
            entry.RemainingQty -= take;
            remaining -= take;
            if (entry.Source == WalletSource.Pharmacy)
            {
                paidFromWallet += take;
                // Xarid paytidagi narx (eski yozuvlarda bo'lmasa - joriy narx): oraliqda narx o'zgarsa hisob buzilmasin.
                paidFromWalletAmount += (entry.UnitPrice ?? medicine.Price) * take;
            }
            else
            {
                freeFromWallet += take;
            }

            _uow.WalletEntries.Update(entry);
        }

        var results = new List<MedicineIssue>();

        if (paidFromWallet > 0)
        {
            results.Add(await AddWalletIssueAsync(session, patientId, medicine, paidFromWallet, paidFromWalletAmount, ct));
        }

        if (freeFromWallet > 0)
        {
            results.Add(await AddWalletIssueAsync(session, patientId, medicine, freeFromWallet, 0m, ct));
        }

        if (remaining > 0)
        {
            // FEFO: eng yaqin muddatli partiyadan; har partiya - alohida berish yozuvi
            var takes = await _stock.TakeAsync(medicine, remaining, ct);
            if (takes is null)
            {
                AddError("Omborda muddati o'tmagan yetarli dori yo'q.");
                return new List<MedicineIssueDto>();
            }

            foreach (var take in takes)
            {
                var pharmacyIssue = new MedicineIssue
                {
                    MedicineId = medicineId,
                    BatchId = take.BatchId,
                    PatientId = patientId,
                    NurseId = session.NurseId,
                    SessionId = session.Id,
                    Quantity = take.Quantity,
                    Source = IssueSource.Pharmacy,
                    PriceAtIssue = medicine.Price * take.Quantity,
                    IssuedAt = DateTimeOffset.UtcNow
                };
                await _uow.MedicineIssues.AddAsync(pharmacyIssue, ct);
                results.Add(pharmacyIssue);
            }
        }

        await _uow.SaveChangesAsync(ct);

        var dtos = results.Select(EntityProjection<MedicineIssue, MedicineIssueDto>.Map).ToList();
        dtos.ForEach(d => d.MedicineName = medicine.Name);
        return dtos;
    }

    private async Task<MedicineIssue> AddWalletIssueAsync(
        Session session, long patientId, Medicine medicine, int quantity, decimal price, CancellationToken ct)
    {
        var issue = new MedicineIssue
        {
            MedicineId = medicine.Id,
            PatientId = patientId,
            NurseId = session.NurseId,
            SessionId = session.Id,
            Quantity = quantity,
            Source = IssueSource.PatientWallet,
            PriceAtIssue = price,
            IssuedAt = DateTimeOffset.UtcNow
        };
        await _uow.MedicineIssues.AddAsync(issue, ct);
        return issue;
    }
}

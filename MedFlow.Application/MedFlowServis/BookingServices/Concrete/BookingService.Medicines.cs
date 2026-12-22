using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.CourseServices;
using MedFlow.Application.MedFlowServis.CourseServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

/// <summary>Bronga dori qo'shish/olib tashlash (ombordan yechish va qaytarish).</summary>
public partial class BookingService
{
    public async Task<List<BookingMedicineDto>?> AddMedicineAsync(long bookingId, int medicineId, int quantity, bool allergyAcknowledged = false, CancellationToken ct = default)
    {
        if (quantity <= 0)
        {
            AddError("Miqdor 0 dan katta bo'lishi kerak.");
            return null;
        }

        var booking = await _uow.Bookings.Query()
            .FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null)
        {
            AddError($"{nameof(Booking)} (Id={bookingId}) topilmadi.");
            return null;
        }

        // Dori faqat bemor kelgan va muolaja davom etayotgan paytda yoziladi
        if (booking.StatusId is not (StatusIdConst.ACCEPTED or StatusIdConst.EXECUTING))
        {
            AddError("Dori faqat \"Kelgan\" yoki \"Jarayonda\" holatidagi bronga qo'shiladi.");
            return null;
        }

        var medicine = await _uow.Medicines.GetByIdAsync(medicineId, ct);
        if (medicine is null)
        {
            AddError($"{nameof(Medicine)} (Id={medicineId}) topilmadi.");
            return null;
        }

        // Allergiya: mos kelsa - to'xtatamiz, hamshira tasdiqlasa (allergyAcknowledged) baribir beriladi
        if (!allergyAcknowledged)
        {
            var allergies = await FindBookingAllergiesAsync(booking.Phone, booking.FullName, ct);
            if (AllergyMatcher.FindConflict(allergies, medicine.Name, medicine.ActiveIngredient) is not null)
            {
                AddError($"{AllergyMatcher.ErrorPrefix} bemor kartasida \"{allergies}\" qayd etilgan - \"{medicine.Name}\" mos kelishi mumkin. " +
                         "Shifokor ko'rsatmasini tekshiring.");
                return null;
            }
        }

        // FEFO: eng yaqin muddatli, hali o'tmagan partiyadan. Muddati o'tgan partiya hech qachon berilmaydi.
        // Ikki hamshira bir vaqtda oxirgi donani bersa - partiya xmin'i ikkinchisini to'xtatadi (409).
        var takes = await _stock.TakeAsync(medicine, quantity, ct);
        if (takes is null)
        {
            var usable = await _stock.GetUsableQtyAsync(medicine.Id, ct);
            AddError(usable == 0 && medicine.StockQty > 0
                ? $"\"{medicine.Name}\" ning omborda turganlarining hammasi muddati o'tgan - berib bo'lmaydi."
                : $"Omborda \"{medicine.Name}\" yetarli emas (berish mumkin: {usable}).");
            return null;
        }

        // Har partiya alohida qator - qaysi partiya kimga berilgani aniq (dori chaqirib olinganda kerak)
        foreach (var take in takes)
        {
            await _uow.BookingMedicines.AddAsync(new BookingMedicine
            {
                BookingId = booking.Id,
                MedicineId = medicine.Id,
                BatchId = take.BatchId,
                NurseId = booking.NurseId,
                Quantity = take.Quantity,
                UnitPrice = medicine.Price,
                TotalPrice = medicine.Price * take.Quantity,
                IssuedAt = DateTimeOffset.UtcNow
            }, ct);
        }

        await _uow.SaveChangesAsync(ct);
        return await LoadMedicinesAsync(booking.Id, ct);
    }

    public async Task<List<BookingMedicineDto>?> RemoveMedicineAsync(long itemId, CancellationToken ct = default)
    {
        var item = await _uow.BookingMedicines.Query()
            .Include(m => m.Booking)
            .Include(m => m.Medicine)
            .FirstOrDefaultAsync(m => m.Id == itemId, ct);
        if (item is null)
        {
            AddError($"Dori qatori (Id={itemId}) topilmadi.");
            return null;
        }

        // Yakunlangan bron cheki o'zgarmasin
        if (item.Booking.StatusId is not (StatusIdConst.ACCEPTED or StatusIdConst.EXECUTING))
        {
            AddError("Yakunlangan yoki bekor qilingan bronning dorilarini o'zgartirib bo'lmaydi.");
            return null;
        }

        // Dori olib tashlansa bron jami summasi kamayadi. Agar mijoz allaqachon ko'proq to'lagan bo'lsa,
        // ortiqcha to'lov paydo bo'ladi va uni qaytarish yo'li yo'q - shuning uchun avval to'lovni tuzatish kerak.
        // To'lov qabul qilish bilan bir xil qulf: tekshiruv va o'chirish orasida yangi to'lov tushmaydi.
        string? error = null;
        await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireRecordLockAsync(BookingMoneyLockScope, item.BookingId, ct);

            var paid = await _uow.BookingPayments.Query()
                .Where(p => p.BookingId == item.BookingId)
                .SumAsync(p => p.Amount, ct);
            var medicines = await _uow.BookingMedicines.Query()
                .Where(m => m.BookingId == item.BookingId)
                .SumAsync(m => m.TotalPrice, ct);
            var newGrandTotal = item.Booking.TotalPrice + medicines - item.TotalPrice;
            if (paid > newGrandTotal)
            {
                error = $"Bu bron uchun {Money(paid)} to'langan. Dorini olib tashlasangiz jami {Money(newGrandTotal)} bo'lib, " +
                        "mijoz ortiqcha to'lagan bo'lib qoladi. Avval ortiqcha to'lovni o'chiring (Admin).";
                return false;
            }

            // Ishlatilmagan dori o'zi olingan partiyaga qaytadi
            await _stock.ReturnAsync(item.Medicine, item.BatchId, item.Quantity, ct);
            _uow.BookingMedicines.Remove(item);
            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (error is not null)
        {
            AddError(error);
            return null;
        }

        return await LoadMedicinesAsync(item.BookingId, ct);
    }

    public async Task<long?> GetBookingIdOfMedicineAsync(long itemId, CancellationToken ct = default)
    {
        return await _uow.BookingMedicines.Query()
            .Where(m => m.Id == itemId)
            .Select(m => (long?)m.BookingId)
            .FirstOrDefaultAsync(ct);
    }
}

using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.CourseServices;
using MedFlow.Application.MedFlowServis.CourseServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

/// <summary>Bron to'lovlari va qarzdorlar.</summary>
public partial class BookingService
{
    public async Task<GetListBronDto?> ReceivePaymentAsync(long bookingId, ReceiveBookingPaymentRequest request, long? receivedByUserId, CancellationToken ct = default)
    {
        var parts = request.Parts is { Count: > 0 }
            ? request.Parts
            : new List<PaymentPartRequest> { new() { Amount = request.Amount, Method = request.Method } };
        var total = parts.Sum(p => p.Amount);

        if (parts.Any(p => p.Amount <= 0))
        {
            AddError("To'lov summasi 0 dan katta bo'lishi kerak.");
            return null;
        }

        if (parts.Any(p => !Enum.IsDefined(p.Method)))
        {
            AddError("To'lov usuli noto'g'ri.");
            return null;
        }

        // Qoldiqni o'qish, tekshirish va yozish bitta qulf ostida: ikki kassir (yoki ikki marta bosish)
        // bir vaqtda to'lov kiritsa, ikkinchisi birinchisi tugashini kutadi va yangi qoldiqni ko'radi.
        // Aks holda ikkalasi ham eski qoldiq bilan tekshiruvdan o'tib, ortiqcha pul yozilardi.
        string? error = null;
        await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireRecordLockAsync(BookingMoneyLockScope, bookingId, ct);

            var booking = await LoadBronAsync(bookingId, ct);
            if (booking is null)
            {
                error = $"{nameof(Booking)} (Id={bookingId}) topilmadi.";
                return false;
            }

            if (booking.StatusId == StatusIdConst.CANCELED)
            {
                error = "Bekor qilingan bron uchun to'lov qabul qilinmaydi.";
                return false;
            }

            var remaining = booking.GrandTotal - booking.PaidTotal;
            if (remaining <= 0)
            {
                error = "Bu bron to'liq to'langan.";
                return false;
            }

            // "To'landiga o'tkazish" (Parts) - kam ham, ko'p ham bo'lmasin. Avans esa qarzdan kam bo'lishi mumkin
            if (request.Parts is { Count: > 0 } && total != remaining)
            {
                error = $"Summa to'g'ri kelmadi. To'lanadigan summa: {Money(remaining)}, kiritilgan: {Money(total)}.";
                return false;
            }

            if (total > remaining)
            {
                error = $"Summa qarzdan ko'p. Qolgan to'lov: {Money(remaining)}.";
                return false;
            }

            var receivedAt = DateTimeOffset.UtcNow;
            foreach (var part in parts)
            {
                await _uow.BookingPayments.AddAsync(new BookingPayment
                {
                    BookingId = bookingId,
                    Amount = part.Amount,
                    Method = part.Method,
                    Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                    ReceivedByUserId = receivedByUserId,
                    ReceivedAt = receivedAt
                }, ct);
            }
            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (error is not null)
        {
            AddError(error);
            return null;
        }

        var updated = (await LoadBronAsync(bookingId, ct))!;
        var phone = await _uow.Bookings.Query().Where(b => b.Id == bookingId).Select(b => b.Phone).FirstAsync(ct);
        var amount = parts.Count == 1
            ? $"{Money(total)} ({MethodName(parts[0].Method)})"
            : $"{Money(total)} ({string.Join(" + ", parts.Select(p => $"{MethodName(p.Method)} {Money(p.Amount)}"))})";
        await _notifications.NotifyPhoneAsync(phone,
            $"💳 To'lov qabul qilindi: {amount}, bron #{bookingId}.\n" +
            (updated.Debt > 0
                ? $"Qolgan to'lov: {Money(updated.Debt)}"
                : "Bron to'liq to'landi. Rahmat!"), ct);
        await _notifications.NotifyNurseAsync(updated.NurseId,
            $"💳 Bemor to'lovi qabul qilindi: {amount}\n" +
            $"Bron #{bookingId}, {updated.BookingDate} {updated.BookingTime}\nBemor: {updated.FullName}\n" +
            (updated.Debt > 0
                ? $"Qolgan to'lov: {Money(updated.Debt)}"
                : "✅ To'liq to'landi"), ct);

        return updated;
    }

    private static string MethodName(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "naqd",
        PaymentMethod.Card => "karta",
        PaymentMethod.BankTransfer => "hisob raqam",
        _ => method.ToString() // Click, Payme
    };

    public async Task<GetListBronDto?> DeletePaymentAsync(long paymentId, CancellationToken ct = default)
    {
        var payment = await _uow.BookingPayments.GetByIdAsync(paymentId, ct);
        if (payment is null)
        {
            AddError($"{nameof(BookingPayment)} (Id={paymentId}) topilmadi.");
            return null;
        }

        _uow.BookingPayments.Remove(payment);
        await _uow.SaveChangesAsync(ct);

        return await LoadBronAsync(payment.BookingId, ct);
    }

    public async Task<BookingDebtorsDto> GetDebtorsAsync(CancellationToken ct = default)
    {
        // Tashrif bo'lib o'tgan (yakunlangan) bronlar; dorilar va to'lovlar bitta so'rov bilan to'ldiriladi,
        // qarz (jami - to'langan) xotirada hisoblanadi - ichma-ich agregatlarsiz, ishonchli SQL.
        var all = await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.StatusId == StatusIdConst.FINISHED)
            .OrderBy(b => b.BookingDate)
            .ThenBy(b => b.BookingTime)
            .ProjectTo<GetListBronDto>()
            .ToListAsync(ct);

        await FillMedicinesAsync(all, ct);
        var list = all.Where(b => b.Debt > 0).ToList();

        return new BookingDebtorsDto
        {
            Items = list,
            Count = list.Count,
            TotalDebt = list.Sum(b => b.Debt)
        };
    }
}

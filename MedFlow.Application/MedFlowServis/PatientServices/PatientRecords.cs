using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.PatientServices;

/// <summary>
/// "Barcha bemorlar" - bazadagi hamma bemor yozuvi: har bir bron alohida qator (kun, hafta, holat bo'yicha
/// cheklovsiz, o'chirilganlari ham) va hali bron qilmagan, faqat ro'yxatdan o'tgan bemorlar.
/// Dashboard'dagi son va oynadagi ro'yxat bir xil chiqishi uchun qoida shu yerda turadi.
/// </summary>
public static class PatientRecords
{
    public static IQueryable<Booking> Bookings(IUnitOfWork uow) => uow.Bookings.Query();

    /// <summary>Birorta ham broni yo'q kartalar (broni borlar bronlari bilan chiqadi).</summary>
    public static IQueryable<Patient> CardsWithoutBooking(IUnitOfWork uow)
    {
        var bookings = uow.Bookings.Query();

        // Telefon "+998..." yoki eski "998..." ko'rinishida saqlangan bo'lishi mumkin - "+"siz solishtiramiz
        return uow.Patients.Query()
            .Where(p => !bookings.Any(b => b.PatientId == p.Id))
            .Where(p => !bookings.Any(b => b.PatientId == null
                                           && b.FullName.Trim().ToLower() == p.FullName.Trim().ToLower()
                                           && b.Phone.Replace("+", "") == p.Phone.Replace("+", "")));
    }
}

namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>Bronga (qabul paytida) berilgan dori - chekdagi bitta qator.</summary>
public class BookingMedicineDto
{
    public long Id { get; set; }
    public int MedicineId { get; set; }
    public string MedicineName { get; set; } = null!;
    public string? Unit { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 1000, ErrorMessage = "Miqdor 1 dan 1000 gacha bo'lishi kerak.")]
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TotalPrice { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
}

/// <summary>Dorilari to'ldiriladigan bron DTO'lari (BookingDto, GetListBronDto).</summary>
public interface IHaveBookingMedicines
{
    long Id { get; }
    List<BookingMedicineDto> Medicines { get; set; }
    decimal MedicinesTotal { get; set; }
}

public class AddBookingMedicineRequest
{
    public int MedicineId { get; set; }
    public int Quantity { get; set; } = 1;

    /// <summary>Hamshira allergiya ogohlantirishini ko'rib, baribir berishni tasdiqladi.</summary>
    public bool AllergyAcknowledged { get; set; }
}

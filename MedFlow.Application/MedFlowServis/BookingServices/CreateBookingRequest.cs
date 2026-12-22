namespace MedFlow.Application.MedFlowServis.BookingServices;

public class CreateBookingRequest
{
    public string FullName { get; set; } = null!;
    public string Phone { get; set; } = null!;

    /// <summary>"adult" yoki "child".</summary>
    public string PatientType { get; set; } = null!;

    /// <summary>"home" yoki "clinic".</summary>
    public string ServiceType { get; set; } = null!;

    public string? Address { get; set; }
    public string? Landmark { get; set; }
    /// <summary>Tanlangan hamshira. Berilmasa (null yoki 0) - tizim shu vaqtda bo'sh, mos hamshirani o'zi biriktiradi.</summary>
    public int? NurseId { get; set; }

    /// <summary>Avtomatik tanlashda hamshira jinsi (berilmasa - farqi yo'q).</summary>
    public MedFlow.Domain.Enums.Gender? NurseGender { get; set; }

    /// <summary>
    /// Akkauntdagi qaysi bemor uchun (o'zi yoki oila a'zosi). Berilsa, ism va bemor toifasi (bola/katta)
    /// shu kartadan olinadi. Faqat akkaunt egasi o'z oilasidagi kartani tanlay oladi (controller tekshiradi).
    /// </summary>
    public long? PatientId { get; set; }

    /// <summary>"yyyy-MM-dd".</summary>
    public string BookingDate { get; set; } = null!;

    /// <summary>"HH:mm".</summary>
    public string BookingTime { get; set; } = null!;

    /// <summary>
    /// Retsept fayli kaliti - avval POST /Bookings/UploadPrescription ga fayl yuboriladi, u qaytargan
    /// kalit shu yerga yoziladi. (Ilgari Base64 matn yuborilardi va bazani og'irlashtirardi.)
    /// </summary>
    public string? PrescriptionFile { get; set; }
}

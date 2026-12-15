namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>Bronni davolash kursiga aylantirish: kurs parametrlari (hamshira va joy bronnikidan olinadi).</summary>
public class ConvertBookingToCourseRequest
{
    public int ServiceTypeId { get; set; }
    public int DurationDays { get; set; }
    public int TimesPerDay { get; set; }

    /// <summary>"HH:mm", TimesPerDay bilan bir xil uzunlikda.</summary>
    public List<string>? PreferredTimes { get; set; }

    public DateTime StartDate { get; set; }

    /// <summary>Bemor kartasi hali yo'q bo'lsa majburiy (bronda tug'ilgan sana yo'q).</summary>
    public DateTime? BirthDate { get; set; }

    /// <summary>Allergiya (bemor kartasi yangi yaratilayotganda).</summary>
    public string? Allergies { get; set; }

    /// <summary>Bir xil telefonda bir nechta bemor bo'lsa, kerakli kartani aniq ko'rsatish uchun.</summary>
    public long? PatientId { get; set; }
}

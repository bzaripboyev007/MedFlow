namespace MedFlow.Application.MedFlowServis.PatientServices;

/// <summary>"Barcha bemorlar" ro'yxatining bitta qatori (GET /Patients/GetList). Har bir bron - alohida qator.</summary>
public class PatientListDto
{
    /// <summary>Bron raqami. Ro'yxatdan o'tgan, lekin hali bron qilmagan bemorda null.</summary>
    public long? Id { get; set; }

    /// <summary>Bemor F.I.O.</summary>
    public string FullName { get; set; } = null!;

    public string Phone { get; set; } = null!;

    /// <summary>Bron sanasi va vaqti: "2026-12-23 23:50". Bron bo'lmasa null.</summary>
    public string? Date { get; set; }

    public string? NurseFullName { get; set; }

    /// <summary>Bron holati: "Yangi", "Yakunlandi", ... Admin o'chirgan bo'lsa "O'chirilgan". Bron bo'lmasa null.</summary>
    public string? Status { get; set; }

    /// <summary>Oynadagi "Kattalar / Bolalar" filtri uchun.</summary>
    public bool IsChild { get; set; }

    /// <summary>Kartasidagi allergiya - ro'yxatda darhol ko'rinishi uchun. Kartasi yo'q bo'lsa null.</summary>
    public string? Allergies { get; set; }
}

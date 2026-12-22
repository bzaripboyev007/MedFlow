#nullable enable
namespace MedFlow.Application.MedFlowServis.PatientServices;

/// <summary>Akkaunt egasi o'z akkauntiga oila a'zosi (farzandi yoki yaqini) qo'shadi.</summary>
public class AddFamilyMemberRequest
{
    public string FullName { get; set; } = string.Empty;
    public DateTime BirthDate { get; set; }

    /// <summary>"child" (farzandi) yoki "relative" (yaqini, masalan buvisi).</summary>
    public string Relation { get; set; } = string.Empty;

    public string? Allergies { get; set; }
}

/// <summary>Akkauntdagi bemor: egasining o'zi yoki oila a'zosi. Bron qilishda shu ro'yxatdan tanlanadi.</summary>
public class FamilyMemberDto
{
    public long Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public DateTime BirthDate { get; set; }

    /// <summary>"self", "child" yoki "relative".</summary>
    public string Relation { get; set; } = string.Empty;

    /// <summary>Bugun 18 yoshga to'lmagan - bron uchun pediatriya hamshirasi kerak.</summary>
    public bool IsMinor { get; set; }
}

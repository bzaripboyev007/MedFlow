using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.PatientServices;

/// <summary>
/// Bemor kartasi. Maydonlar <see cref="Patient"/> modelidan olinadi:
/// nomi bir xillari avtomatik, farqlilari <see cref="PatientDtoConfig"/> da.
/// </summary>
public class PatientDto : BaseListDto<long>, ILinkToEntity<Patient>
{
    // Id - BaseListDto'da.
    public string FullName { get; set; } = null!;
    public DateTime BirthDate { get; set; }
    public string Phone { get; set; } = null!;
    public long? ParentId { get; set; }
    public bool IsChild { get; set; }
    public string Allergies { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Oxirgi tashrif sanasi ("yyyy-MM-dd"): yakunlangan kurs seansi yoki bemor kelgan bron
    /// (telefon raqami bo'yicha) - qaysi biri keyinroq bo'lsa. Hech qachon kelmagan bo'lsa null.
    /// Modeldan olinmaydi - servis alohida so'rov bilan hisoblaydi.
    /// </summary>
    public DateTime? LastVisitDate { get; set; }

    /// <summary>
    /// Muolaja boshlangan sana va vaqt ("yyyy-MM-ddTHH:mm:ss", klinika mahalliy vaqti): bemorning
    /// eng birinchi tashrifi - birinchi boshlangan kurs seansi yoki u kelgan birinchi bron.
    /// Hali muolaja boshlamagan bo'lsa null. Modeldan olinmaydi - servis hisoblaydi.
    /// </summary>
    public string? TreatmentStartedAt { get; set; }

    /// <summary>
    /// Ro'yxatdan o'tmagan bemor (faqat SortFilter'da): kartasi va login'i yo'q, ma'lumoti bronidan olingan.
    /// Bunda Id = 0, BirthDate va Allergies ma'nosiz.
    /// </summary>
    public bool IsGuest => Id == 0;

    /// <summary>Faqat SortFilter'da: qator qaysi bronniki. Hali bron qilmagan bemorda null.</summary>
    [IgnoreMap]
    public long? BookingId { get; set; }

    /// <summary>Shu bron vaqti: "2026-12-23 23:50".</summary>
    [IgnoreMap]
    public string? BookingAt { get; set; }

    [IgnoreMap]
    public string? NurseName { get; set; }

    /// <summary>Shu bron holati: "Yangi", "Yakunlandi", ... Bronsiz qatorda null.</summary>
    [IgnoreMap]
    public string? BookingStatus { get; set; }

    /// <summary>Admin bu bronni jurnaldan o'chirgan.</summary>
    [IgnoreMap]
    public bool BookingDeleted { get; set; }
}

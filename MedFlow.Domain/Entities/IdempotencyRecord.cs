#nullable enable

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Idempotency-Key bilan kelgan so'rov natijasi: bir xil kalit bilan qayta kelgan so'rov (ikki marta bosish,
/// tarmoq uzilib qayta yuborish) ikkinchi bron/to'lov yaratmaydi, birinchi javob qaytariladi.
/// 24 soatdan keyin o'chiriladi (MaintenanceBackgroundService).
/// </summary>
[Table("IDEMPOTENCY_KEYS", Schema = "ADM")]
public class IdempotencyRecord
{
    /// <summary>SHA-256(foydalanuvchi + endpoint + kalit): bir foydalanuvchining kaliti boshqasinikiga to'qnashmaydi.</summary>
    [Key]
    [Column("KEY_HASH")]
    [StringLength(64)]
    public string KeyHash { get; set; } = null!;

    /// <summary>So'rov tanasining SHA-256'i: bir kalit boshqa ma'lumot bilan qayta ishlatilsa rad etiladi.</summary>
    [Required]
    [Column("REQUEST_HASH")]
    [StringLength(64)]
    public string RequestHash { get; set; } = null!;

    /// <summary>null - so'rov hali bajarilmoqda.</summary>
    [Column("STATUS_CODE")]
    public int? StatusCode { get; set; }

    [Column("RESPONSE_BODY")]
    public string? ResponseBody { get; set; }

    [Column("CREATED_AT")]
    public DateTimeOffset CreatedAt { get; set; }
}

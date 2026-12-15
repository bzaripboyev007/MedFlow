using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Kim, qachon, nimani o'zgartirdi. AuditInterceptor SaveChanges paytida avtomatik yozadi -
/// servislar bu jadvalga o'zi yozmaydi.
/// </summary>
[Table("AUDIT_LOGS", Schema = "ADM")]
public partial class AuditLog : IHaveIdProp<long>
{
    [Key]
    [Column("ID")]
    public long Id { get; set; }

    /// <summary>null - tizim (fon servislari, anonim so'rovlar).</summary>
    [Column("USER_ID")]
    public long? UserId { get; set; }

    /// <summary>Entity nomi: "Medicine", "Payment" va h.k.</summary>
    [Column("ENTITY")]
    [StringLength(100)]
    public string Entity { get; set; }

    [Column("ENTITY_ID")]
    [StringLength(50)]
    public string EntityId { get; set; }

    /// <summary>Added / Modified / Deleted.</summary>
    [Column("ACTION")]
    [StringLength(20)]
    public string Action { get; set; }

    /// <summary>{"Price": {"Old": 5000, "New": 7000}, ...}</summary>
    [Column("CHANGES", TypeName = "jsonb")]
    public string Changes { get; set; }

    /// <summary>Haqiqiy UTC vaqt.</summary>
    [Column("CREATED_AT")]
    public DateTimeOffset CreatedAt { get; set; }

    [ForeignKey(nameof(UserId))]
    public virtual User User { get; set; }
}

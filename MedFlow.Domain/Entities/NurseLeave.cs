using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

/// <summary>Hamshira ishlamaydigan kunlar oralig'i (ta'til, kasallik). Ikki chegara ham kiradi.</summary>
[Table("NURSE_LEAVES", Schema = "HRM")]
public partial class NurseLeave : IHaveIdProp<int>
{
    [Key]
    [Column("ID")]
    [Precision(10)]
    public int Id { get; set; }

    [Column("NURSE_ID")]
    [Precision(10)]
    public int NurseId { get; set; }

    [Column("FROM_DATE", TypeName = "date")]
    public DateTime FromDate { get; set; }

    /// <summary>Shu kun ham kiradi.</summary>
    [Column("TO_DATE", TypeName = "date")]
    public DateTime ToDate { get; set; }

    /// <summary>"Ta'til", "Kasallik" va h.k.</summary>
    [Column("REASON")]
    [StringLength(300)]
    public string Reason { get; set; }

    [Column("CREATED_AT")]
    public DateTimeOffset CreatedAt { get; set; }

    [ForeignKey(nameof(NurseId))]
    public virtual Nurse Nurse { get; set; }
}

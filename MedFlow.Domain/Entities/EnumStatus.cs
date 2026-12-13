using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Statuslar spravochnigi (ADM.ENUM_STATUS). Barcha jadvallar holatni STATUS_ID orqali
/// shu jadvalga bog'laydi. ID'lar qo'lda beriladi (StatusIdConst bilan bir xil).
/// </summary>
[Table("ENUM_STATUS", Schema = "ADM")]
public partial class EnumStatus : IHaveIdProp<int>
{
    [Key]
    [Column("ID")]
    [Precision(10)]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; }

    /// <summary>Kod: "CREATED", "EXECUTING", ... (StatusIdConst'dagi nom).</summary>
    [Required]
    [Column("CODE")]
    [StringLength(50)]
    public string Code { get; set; } = null!;

    [Required]
    [Column("NAME_RU")]
    [StringLength(100)]
    public string NameRu { get; set; } = null!;

    [Required]
    [Column("NAME_UZ_CYRL")]
    [StringLength(100)]
    public string NameUzCyrl { get; set; } = null!;

    [Required]
    [Column("NAME_UZ")]
    [StringLength(100)]
    public string NameUz { get; set; } = null!;

    [Required]
    [Column("NAME_EN")]
    [StringLength(100)]
    public string NameEn { get; set; } = null!;
}

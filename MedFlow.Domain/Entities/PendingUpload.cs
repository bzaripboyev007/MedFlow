using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Anonim bron formasi orqali yuklangan, lekin hali bronga biriktirilmagan retsept fayli.
/// Bron yaratilganda yozuv o'chiriladi (kalit bir marta ishlatiladi). 24 soatda biriktirilmagan
/// fayllar fon xizmati tomonidan o'chiriladi - ilgari ular xotirada abadiy qolib ketardi.
/// </summary>
[Table("PENDING_UPLOADS", Schema = "ADM")]
public class PendingUpload
{
    [Key]
    [Column("STORAGE_KEY")]
    [StringLength(300)]
    public string StorageKey { get; set; } = null!;

    [Column("CREATED_AT")]
    public DateTimeOffset CreatedAt { get; set; }
}

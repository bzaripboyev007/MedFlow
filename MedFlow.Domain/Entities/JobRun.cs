using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Kunlik fon ishlari (hamshiralarga kunlik jadval, adminga apteka holati) qaysi kun bajarilganini saqlaydi.
/// Ilgari bu belgi faqat xotirada edi: ilova qayta ishga tushsa yoki ikkita nusxa ishlasa, xabar qayta ketardi.
/// (NAME, RUN_DATE) juftligi noyob - bir kunda bitta ish faqat bir marta "egallanadi".
/// </summary>
[Table("JOB_RUNS", Schema = "ADM")]
[PrimaryKey(nameof(Name), nameof(RunDate))]
public class JobRun
{
    [Column("NAME")]
    [StringLength(100)]
    public string Name { get; set; } = null!;

    [Column("RUN_DATE", TypeName = "date")]
    public DateTime RunDate { get; set; }

    [Column("CREATED_AT")]
    public DateTimeOffset CreatedAt { get; set; }
}

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Hamshiraning haftalik ish vaqti: hafta kuni + boshlanish/tugash (kun boshidan daqiqalarda).
/// Hamshirada bitta ham yozuv bo'lmasa - jadval belgilanmagan, cheklov qo'yilmaydi (eski xatti-harakat).
/// </summary>
[Table("NURSE_WORK_SCHEDULES", Schema = "HRM")]
public partial class NurseWorkSchedule : IHaveIdProp<int>
{
    [Key]
    [Column("ID")]
    [Precision(10)]
    public int Id { get; set; }

    [Column("NURSE_ID")]
    [Precision(10)]
    public int NurseId { get; set; }

    /// <summary>1 = Dushanba ... 7 = Yakshanba (ISO).</summary>
    [Column("DAY_OF_WEEK")]
    public int DayOfWeek { get; set; }

    /// <summary>Masalan 540 = 09:00.</summary>
    [Column("START_MINUTES")]
    public int StartMinutes { get; set; }

    /// <summary>Masalan 1080 = 18:00.</summary>
    [Column("END_MINUTES")]
    public int EndMinutes { get; set; }

    [ForeignKey(nameof(NurseId))]
    public virtual Nurse Nurse { get; set; }
}

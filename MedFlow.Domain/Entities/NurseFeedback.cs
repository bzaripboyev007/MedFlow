using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Bemorning hamshiraga bahosi (1..5). Bitta bron yoki bitta kurs uchun bitta baho:
/// BookingId va CourseId dan aynan bittasi to'ldiriladi. Nurse.Rating shu bahodan hisoblanadi.
/// </summary>
[Table("NURSE_FEEDBACKS", Schema = "CLINIC")]
public partial class NurseFeedback : IHaveIdProp<long>
{
    [Key]
    [Column("ID")]
    public long Id { get; set; }

    [Column("NURSE_ID")]
    [Precision(10)]
    public int NurseId { get; set; }

    [Column("BOOKING_ID")]
    public long? BookingId { get; set; }

    [Column("COURSE_ID")]
    public long? CourseId { get; set; }

    /// <summary>1..5</summary>
    [Column("SCORE")]
    public int Score { get; set; }

    [Column("COMMENT")]
    [StringLength(1000)]
    public string Comment { get; set; }

    [Column("SOURCE")]
    public FeedbackSource Source { get; set; }

    [Column("CREATED_AT")]
    public DateTimeOffset CreatedAt { get; set; }

    [ForeignKey(nameof(NurseId))]
    public virtual Nurse Nurse { get; set; }

    [ForeignKey(nameof(BookingId))]
    public virtual Booking Booking { get; set; }

    [ForeignKey(nameof(CourseId))]
    public virtual TreatmentCourse Course { get; set; }
}

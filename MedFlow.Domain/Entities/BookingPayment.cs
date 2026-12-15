using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Bron bo'yicha kelgan pul (har bir kirim alohida yozuv): avans, qisman to'lov yoki qoldiq.
/// Qancha to'lash kerakligi saqlanmaydi - har doim hisoblanadi (xizmat + dorilar), shuning uchun
/// "to'langan" va "hisob" hech qachon bir-biridan ajralib qolmaydi.
/// </summary>
[Table("BOOKING_PAYMENTS", Schema = "CLINIC")]
public partial class BookingPayment : IHaveIdProp<long>
{
    [Key]
    [Column("ID")]
    [Precision(19)]
    public long Id { get; set; }

    [Column("BOOKING_ID")]
    [Precision(19)]
    public long BookingId { get; set; }

    [Column("AMOUNT")]
    [Precision(18, 2)]
    public decimal Amount { get; set; }

    [Column("METHOD")]
    public PaymentMethod Method { get; set; }

    /// <summary>"Avans", "Qoldiq" va h.k.</summary>
    [Column("NOTE")]
    [StringLength(300)]
    public string Note { get; set; }

    /// <summary>Pulni qabul qilgan xodim (IDM.USERS).</summary>
    [Column("RECEIVED_BY_USER_ID")]
    [Precision(19)]
    public long? ReceivedByUserId { get; set; }

    [Column("RECEIVED_AT")]
    public DateTimeOffset ReceivedAt { get; set; }

    [ForeignKey(nameof(BookingId))]
    public virtual Booking Booking { get; set; }

    [ForeignKey(nameof(ReceivedByUserId))]
    public virtual User ReceivedBy { get; set; }
}

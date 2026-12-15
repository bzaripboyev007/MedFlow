using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Bron (onlayn qabul) paytida hamshira bemorga bergan dori. Berilganda ombordan (Medicine.StockQty)
/// darhol ayiriladi; narx o'sha paytdagi narx bilan saqlanadi - keyin dori narxi o'zgarsa ham chek o'zgarmaydi.
/// </summary>
[Table("BOOKING_MEDICINES", Schema = "CLINIC")]
public partial class BookingMedicine : IHaveIdProp<long>
{
    [Key]
    [Column("ID")]
    [Precision(19)]
    public long Id { get; set; }

    [Column("BOOKING_ID")]
    [Precision(19)]
    public long BookingId { get; set; }

    [Column("MEDICINE_ID")]
    [Precision(10)]
    public int MedicineId { get; set; }

    /// <summary>Dorini bergan hamshira (admin bergan bo'lsa - bronning hamshirasi).</summary>
    [Column("NURSE_ID")]
    [Precision(10)]
    public int NurseId { get; set; }

    /// <summary>Qaysi partiyadan berilgan (FEFO). Eski yozuvlarda null.</summary>
    [Column("BATCH_ID")]
    [Precision(19)]
    public long? BatchId { get; set; }

    [ForeignKey(nameof(BatchId))]
    public virtual MedicineBatch Batch { get; set; }

    [Column("QUANTITY")]
    public int Quantity { get; set; }

    /// <summary>Bir dona narxi - berilgan paytdagi.</summary>
    [Column("UNIT_PRICE")]
    [Precision(18, 2)]
    public decimal UnitPrice { get; set; }

    /// <summary>UnitPrice * Quantity.</summary>
    [Column("TOTAL_PRICE")]
    [Precision(18, 2)]
    public decimal TotalPrice { get; set; }

    [Column("ISSUED_AT")]
    public DateTimeOffset IssuedAt { get; set; }

    [ForeignKey(nameof(BookingId))]
    public virtual Booking Booking { get; set; } = null!;

    [ForeignKey(nameof(MedicineId))]
    public virtual Medicine Medicine { get; set; } = null!;

    [ForeignKey(nameof(NurseId))]
    public virtual Nurse Nurse { get; set; } = null!;
}

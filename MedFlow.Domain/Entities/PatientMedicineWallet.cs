using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

[Table("PATIENT_MEDICINE_WALLETS", Schema = "PHARMACY")]
public partial class PatientMedicineWallet : IHaveIdProp<long>
{
    [Key]
    [Column("ID")]
    [Precision(19)]
    public long Id { get; set; }

    [Column("PATIENT_ID")]
    [Precision(19)]
    public long PatientId { get; set; }

    [Column("MEDICINE_ID")]
    [Precision(10)]
    public int MedicineId { get; set; }

    /// <summary>Qaysi partiyadan berilgan (FEFO). Eski yozuvlarda null.</summary>
    [Column("BATCH_ID")]
    [Precision(19)]
    public long? BatchId { get; set; }

    [ForeignKey(nameof(BatchId))]
    public virtual MedicineBatch Batch { get; set; }

    [Column("PURCHASED_QTY")]
    public int PurchasedQty { get; set; }

    [Column("REMAINING_QTY")]
    public int RemainingQty { get; set; }

    /// <summary>
    /// PostgreSQL tizim ustuni xmin - concurrency token. Ikki hamshira bir vaqtda oxirgi dorini bersa,
    /// ikkinchisining SaveChanges'i DbUpdateConcurrencyException beradi (qoldiq manfiy bo'lmaydi).
    /// </summary>
    // Npgsql: [Timestamp] uint avtomatik ravishda xmin tizim ustuniga bog'lanadi (yangi ustun yaratilmaydi)
    [Timestamp]
    public uint Version { get; set; }

    /// <summary>Dorixonadan olinganda xarid paytidagi bir dona narxi (eski yozuvlarda null - joriy narx olinadi).</summary>
    [Column("UNIT_PRICE")]
    [Precision(18, 2)]
    public decimal? UnitPrice { get; set; }

    [Column("SOURCE")]
    public WalletSource Source { get; set; }

    [Column("PURCHASED_AT")]
    public DateTimeOffset PurchasedAt { get; set; }

    // --- Kurs tugagach qoldiqni hal qilish (omborga qaytarish yoki bemorga berish) ---

    /// <summary>Qaysi kurs yopilganda qoldiq hal qilindi (shu kurs to'loviga kiradi).</summary>
    [Column("SETTLED_COURSE_ID")]
    [Precision(19)]
    public long? SettledCourseId { get; set; }

    [Column("SETTLE_ACTION")]
    public WalletLeftoverAction? SettleAction { get; set; }

    /// <summary>Hal qilingan paytdagi qoldiq miqdori.</summary>
    [Column("SETTLED_QTY")]
    public int SettledQty { get; set; }

    /// <summary>Bemorga berilganda shu paytdagi dona narxi (keyin narx o'zgarsa ham to'lov to'g'ri qoladi).</summary>
    [Column("SETTLED_UNIT_PRICE")]
    [Precision(18, 2)]
    public decimal? SettledUnitPrice { get; set; }

    [Column("SETTLED_AT")]
    public DateTimeOffset? SettledAt { get; set; }

    [ForeignKey(nameof(SettledCourseId))]
    public virtual TreatmentCourse SettledCourse { get; set; }

    [ForeignKey(nameof(PatientId))]
    public virtual Patient Patient { get; set; }

    [ForeignKey(nameof(MedicineId))]
    public virtual Medicine Medicine { get; set; }
}

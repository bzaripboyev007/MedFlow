using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Dori partiyasi: bitta kirim (yetkazib berish) - o'z yaroqlilik muddati va qoldig'i bilan.
/// Bir dorining 2-3 xil muddatli partiyasi bo'lishi oddiy holat. Dori berishda FEFO qoidasi:
/// eng yaqin muddatli, lekin hali o'tmagan partiyadan olinadi.
/// Medicine.StockQty = barcha partiyalar qoldig'i yig'indisi, Medicine.ExpiryDate = eng yaqin muddat
/// (ikkalasi partiyalardan hisoblanib, sinxron yangilanadi).
/// </summary>
[Table("MEDICINE_BATCHES", Schema = "PHARMACY")]
public partial class MedicineBatch : IHaveIdProp<long>
{
    [Key]
    [Column("ID")]
    [Precision(19)]
    public long Id { get; set; }

    [Column("MEDICINE_ID")]
    [Precision(10)]
    public int MedicineId { get; set; }

    /// <summary>Partiya (seriya) raqami - qadoqdagi, dori chaqirib olinganda kerak bo'ladi.</summary>
    [Column("BATCH_NO")]
    [StringLength(50)]
    public string BatchNo { get; set; }

    [Column("EXPIRY_DATE", TypeName = "date")]
    public DateTime ExpiryDate { get; set; }

    [Column("RECEIVED_QTY")]
    public int ReceivedQty { get; set; }

    [Column("REMAINING_QTY")]
    public int RemainingQty { get; set; }

    /// <summary>Kirim (xarid) narxi - foyda hisobi uchun. Sotuv narxi Medicine.Price da.</summary>
    [Column("PURCHASE_PRICE")]
    [Precision(18, 2)]
    public decimal PurchasePrice { get; set; }

    [Column("RECEIVED_AT")]
    public DateTimeOffset ReceivedAt { get; set; }

    /// <summary>Muddati o'tgani uchun hisobdan chiqarilgan vaqt (qoldiq 0 ga tushiriladi).</summary>
    [Column("WRITTEN_OFF_AT")]
    public DateTimeOffset? WrittenOffAt { get; set; }

    /// <summary>Hisobdan chiqarilgan miqdor (hisobot uchun).</summary>
    [Column("WRITTEN_OFF_QTY")]
    public int WrittenOffQty { get; set; }

    // Npgsql: [Timestamp] uint -> xmin tizim ustuni (ikki kishi bir vaqtda oxirgi donani olmasin)
    [Timestamp]
    public uint Version { get; set; }

    [ForeignKey(nameof(MedicineId))]
    public virtual Medicine Medicine { get; set; }
}

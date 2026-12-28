using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MedFlow.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Domain.Entities;

/// <summary>
/// Bemorning "Hamshira xizmatini bron qilish" formasi orqali yuborgan so'rovi.
/// Ro'yxatdan o'tmagan mehmon ham yubora oladi (onlayn qabul).
/// </summary>
[Table("BOOKINGS", Schema = "CLINIC")]
public partial class Booking : IHaveIdProp<long>
{
    [Key]
    [Column("ID")]
    [Precision(19)]
    public long Id { get; set; }

    [Column("FULL_NAME")]
    [StringLength(200)]
    public string FullName { get; set; } = null!;

    [Column("PHONE")]
    [StringLength(30)]
    public string Phone { get; set; } = null!;

    /// <summary>"adult" yoki "child".</summary>
    [Column("PATIENT_TYPE")]
    [StringLength(20)]
    public string PatientType { get; set; } = null!;

    /// <summary>"home" (uyga chaqirish) yoki "clinic" (klinikaga kelish).</summary>
    [Column("SERVICE_TYPE")]
    [StringLength(20)]
    public string ServiceType { get; set; } = null!;

    [Column("ADDRESS")]
    [StringLength(500)]
    public string Address { get; set; }

    [Column("LANDMARK")]
    [StringLength(300)]
    public string Landmark { get; set; }

    [Column("NURSE_ID")]
    [Precision(10)]
    public int NurseId { get; set; }

    /// <summary>"yyyy-MM-dd" ko'rinishida (frontend date input qiymati).</summary>
    [Column("BOOKING_DATE")]
    [StringLength(10)]
    public string BookingDate { get; set; } = null!;

    /// <summary>"HH:mm" ko'rinishida (frontend time input qiymati).</summary>
    [Column("BOOKING_TIME")]
    [StringLength(5)]
    public string BookingTime { get; set; } = null!;

    [Column("PRESCRIPTION_FILE")]
    [StringLength(300)]
    public string PrescriptionFile { get; set; }

    /// <summary>
    /// ESKIRGAN: eski bronlarda retsept Base64 data URL sifatida. Yangi bronlar faylni xotiraga saqlaydi
    /// (PrescriptionFile = fayl kaliti); eskilari birinchi ochilganda ko'chiriladi va bu ustun tozalanadi.
    /// </summary>
    [Column("PRESCRIPTION_URL", TypeName = "text")]
    public string PrescriptionUrl { get; set; }

    /// <summary>Holat ID'si - ADM.ENUM_STATUS.ID ga bog'langan (StatusIdConst).</summary>
    [Column("STATUS_ID")]
    public int StatusId { get; set; }

    [Column("TOTAL_PRICE")]
    [Precision(18, 2)]
    public decimal TotalPrice { get; set; }

    /// <summary>
    /// TotalPrice ichidagi yo'l haqi (bron yaratilgan paytdagi). Tushum hisobotida xizmat / yo'l haqi
    /// bo'linishi keyin sozlama o'zgarsa ham to'g'ri qolsin. Eski bronlarda null.
    /// </summary>
    [Column("HOME_VISIT_FEE")]
    [Precision(18, 2)]
    public decimal? HomeVisitFee { get; set; }

    [Column("CREATED_AT")]
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Bemor kelgan ("Kelgan" holati) vaqt. Klinika devor soati (ClinicClock.Now), seanslar kabi.</summary>
    [Column("ARRIVED_AT")]
    public DateTimeOffset? ArrivedAt { get; set; }

    /// <summary>Muolaja boshlangan ("Jarayonda") vaqt. Devor soati.</summary>
    [Column("STARTED_AT")]
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Muolaja tugagan ("Yakunlandi") vaqt. Devor soati. Hamshira ishlagan vaqtini hisoblash uchun.</summary>
    [Column("FINISHED_AT")]
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>Tashrifdan oldingi Telegram eslatma yuborilgan vaqt (ikki marta yubormaslik uchun).</summary>
    [Column("REMINDER_SENT_AT")]
    public DateTimeOffset? ReminderSentAt { get; set; }

    /// <summary>
    /// Admin o'chirgan bron (soft delete). Bemor, hamshira ro'yxatlarida ko'rinmaydi,
    /// lekin asl STATUS saqlanadi va dashboard / tushum hisobotiga kiraveradi.
    /// </summary>
    [Column("IS_DELETED")]
    public bool IsDeleted { get; set; }

    [Column("DELETED_AT")]
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>Bron kursga aylantirilganda bog'langan bemor kartasi (telefon bo'yicha emas, aniq bog'lanish).</summary>
    [Column("PATIENT_ID")]
    [Precision(19)]
    public long? PatientId { get; set; }

    /// <summary>Shu bronning davomi bo'lgan davolash kursi (bron "birinchi aloqa", kurs - "davolash").</summary>
    [Column("CONVERTED_COURSE_ID")]
    [Precision(19)]
    public long? ConvertedCourseId { get; set; }

    /// <summary>
    /// Hamshira shu bronga biriktirilgan (yoki boshqa hamshiraga o'tkazilgan) vaqt. Haqiqiy UTC.
    /// Shu vaqtdan 10 daqiqa ichida hamshira "Qabul qildim" bosmasa, bron boshqa bo'sh hamshiraga o'tadi.
    /// Eski bronlarda null - ularga bu qoida qo'llanmaydi.
    /// </summary>
    [Column("NURSE_ASSIGNED_AT")]
    public DateTimeOffset? NurseAssignedAt { get; set; }

    /// <summary>Biriktirilgan hamshira "Qabul qildim" bosgan vaqt (haqiqiy UTC). Null - hali tasdiqlamagan.</summary>
    [Column("NURSE_CONFIRMED_AT")]
    public DateTimeOffset? NurseConfirmedAt { get; set; }

    /// <summary>
    /// Javob bermagani uchun bron olib qo'yilgan hamshiralar (",3,7," ko'rinishida). Bron ularga qayta
    /// avtomatik qaytarilmaydi.
    /// </summary>
    [Column("SKIPPED_NURSE_IDS")]
    [StringLength(500)]
    public string SkippedNurseIds { get; set; }

    /// <summary>Boshqa bo'sh hamshira topilmagani haqida adminga xabar yuborilgan vaqt (bir marta yuborish uchun).</summary>
    [Column("ASSIGN_ALERT_SENT_AT")]
    public DateTimeOffset? AssignAlertSentAt { get; set; }

    /// <summary>Admin bronni boshqa hamshiraga o'tkazgandagi sabab (oxirgisi; to'liq tarix audit logda).</summary>
    [Column("REASSIGN_REASON")]
    [StringLength(500)]
    public string ReassignReason { get; set; }

    /// <summary>Yakunlangandagi chek bemorga Telegram orqali yetkazildimi. Null - chek yuborilmagan (eski yoki yakunlanmagan bron).</summary>
    [Column("RECEIPT_SENT_TO_PATIENT")]
    public bool? ReceiptSentToPatient { get; set; }

    [Column("RECEIPT_SENT_TO_NURSE")]
    public bool? ReceiptSentToNurse { get; set; }

    /// <summary>Kamida bitta adminga yetkazilgan bo'lsa true.</summary>
    [Column("RECEIPT_SENT_TO_ADMIN")]
    public bool? ReceiptSentToAdmin { get; set; }

    [ForeignKey(nameof(NurseId))]
    public virtual Nurse Nurse { get; set; } = null!;

    /// <summary>Qabul paytida berilgan dorilar (bemor chekida xizmat narxiga qo'shiladi).</summary>
    [InverseProperty(nameof(BookingMedicine.Booking))]
    public virtual ICollection<BookingMedicine> Medicines { get; set; } = new HashSet<BookingMedicine>();

    /// <summary>Holat spravochnigi (ADM.ENUM_STATUS) - STATUS_ID orqali.</summary>
    [ForeignKey(nameof(StatusId))]
    public virtual EnumStatus Status { get; set; } = null!;
}

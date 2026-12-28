using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.MedFlowServis.CourseServices;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

public interface IBookingService : IStatusGeneric
{
    Task<BookingDto?> CreateAsync(CreateBookingRequest request, CancellationToken ct = default);

    /// <summary>Bron retseptini tekshirib fayl xotirasiga saqlaydi. Qaytaradi - fayl kaliti (Create'da PrescriptionFile).</summary>
    Task<string?> UploadPrescriptionAsync(Stream content, string fileName, CancellationToken ct = default);

    /// <summary>Bron retsepti faylini o'qiydi (eski Base64 yozuvlarni ham - ularni fayl xotirasiga ko'chiradi).</summary>
    Task<StoredFile?> GetPrescriptionAsync(long bookingId, CancellationToken ct = default);
    Task<List<BookingDto>> ListAsync(int? nurseId = null, bool includeDeleted = false, CancellationToken ct = default);

    /// <summary>
    /// Foydalanuvchining o'z bronlari - uning telefon raqami bo'yicha, yangilari birinchi.
    /// includeAll = true (Admin) bo'lsa - barcha bronlar. O'chirilganlar hech qachon qaytmaydi.
    /// </summary>
    Task<List<GetListBronDto>> GetListBronAsync(long userId, bool includeAll = false, CancellationToken ct = default);

    /// <summary>Bronni o'chiradi (soft delete): IsDeleted = true, status saqlanadi. Bemordan yashiriladi, hisobotda qoladi.</summary>
    Task<BookingDto?> DeleteAsync(long id, CancellationToken ct = default);
    Task<BookingDto?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<BookingDto?> UpdateStatusAsync(long id, int? statusId, bool allowAnyTransition = false, CancellationToken ct = default);

    /// <summary>
    /// Hamshira "Qabul qildim" bosdi. Faqat shu bronga hozir biriktirilgan hamshira (nurseId) tasdiqlay oladi;
    /// bron boshqasiga o'tkazilgan bo'lsa - rad etiladi. Ikkinchi bosish hech narsani o'zgartirmaydi.
    /// </summary>
    Task<BookingDto?> NurseConfirmAsync(long bookingId, int nurseId, CancellationToken ct = default);

    /// <summary>Telegram'dagi "Qabul qildim" tugmasi: chat egasi shu bronning hamshirasi bo'lsagina. Qaytaradi - javob matni.</summary>
    Task<string> NurseConfirmFromTelegramAsync(long bookingId, long chatId, CancellationToken ct = default);

    /// <summary>Admin bronni sabab bilan boshqa (bo'sh, mos) hamshiraga o'tkazadi. Yakunlash huquqi yangi hamshiraga o'tadi.</summary>
    Task<BookingDto?> ReassignAsync(long bookingId, int newNurseId, string? reason, CancellationToken ct = default);

    /// <summary>
    /// 10 daqiqada qabul qilinmagan "Yangi" bronlarni boshqa bo'sh hamshiraga o'tkazadi (background service chaqiradi).
    /// Qaytaradi - nechta bron o'tkazildi.
    /// </summary>
    Task<int> ReassignUnconfirmedAsync(CancellationToken ct = default);

    /// <summary>Berilgan kun ("yyyy-MM-dd") tushumi. Bekor qilingan bronlar hisobga kirmaydi. Sana berilmasa - bugun.</summary>
    Task<BookingRevenueDto?> GetRevenueAsync(string? date, CancellationToken ct = default);

    /// <summary>
    /// Qabul paytida bemorga dori beradi: ombordan ayiradi va bronga yozadi. Faqat "Kelgan"/"Jarayonda" bronga.
    /// Qaytaradi - bronning yangilangan dorilar ro'yxati.
    /// </summary>
    Task<List<BookingMedicineDto>?> AddMedicineAsync(long bookingId, int medicineId, int quantity, bool allergyAcknowledged = false, CancellationToken ct = default);

    /// <summary>Xato qo'shilgan dorini olib tashlaydi va omborga qaytaradi. Qaytaradi - bronning dorilari.</summary>
    Task<List<BookingMedicineDto>?> RemoveMedicineAsync(long itemId, CancellationToken ct = default);

    /// <summary>Dori qatori qaysi bronga tegishli (egalikni tekshirish uchun). Topilmasa - null.</summary>
    Task<long?> GetBookingIdOfMedicineAsync(long itemId, CancellationToken ct = default);

    /// <summary>
    /// Bron bo'yicha pul qabul qilish (avans, qisman yoki qoldiq). Qarzdan ortiq summa qabul qilinmaydi.
    /// Qaytaradi - bronning yangilangan holati (to'lovlari bilan).
    /// </summary>
    Task<GetListBronDto?> ReceivePaymentAsync(long bookingId, ReceiveBookingPaymentRequest request, long? receivedByUserId, CancellationToken ct = default);

    /// <summary>Xato kiritilgan to'lovni o'chirish (faqat admin).</summary>
    Task<GetListBronDto?> DeletePaymentAsync(long paymentId, CancellationToken ct = default);

    /// <summary>Qarzdorlar: yakunlangan, lekin to'liq to'lanmagan bronlar.</summary>
    Task<BookingDebtorsDto> GetDebtorsAsync(CancellationToken ct = default);

    /// <summary>Bemor o'z "Yangi" bronini boshqa kun/vaqtga ko'chiradi (hamshira o'sha).</summary>
    Task<GetListBronDto?> PatientRescheduleAsync(long bookingId, PatientRescheduleRequest request, long userId, CancellationToken ct = default);

    /// <summary>Bemor o'z "Yangi" bronini bekor qiladi.</summary>
    /// <summary>Bronni davolash kursiga aylantiradi: bemor topiladi/yaratiladi, retsept ko'chiriladi, kurs ochiladi, bron yakunlanadi.</summary>
    Task<CourseDto?> ConvertToCourseAsync(long bookingId, ConvertBookingToCourseRequest request, CancellationToken ct = default);

    Task<GetListBronDto?> PatientCancelAsync(long bookingId, long userId, CancellationToken ct = default);

    /// <summary>Telegram "❌ Bekor qilish" tugmasidan. Javob matnini qaytaradi.</summary>
    Task<string> PatientCancelFromTelegramAsync(long bookingId, long chatId, CancellationToken ct = default);
}

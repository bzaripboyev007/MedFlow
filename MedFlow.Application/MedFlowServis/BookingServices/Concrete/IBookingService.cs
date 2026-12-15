using MedFlow.Application.Common.Interfaces;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

public interface IBookingService : IStatusGeneric
{
    Task<BookingDto?> CreateAsync(CreateBookingRequest request, CancellationToken ct = default);

    /// <summary>Bron retseptini tekshirib fayl xotirasiga saqlaydi. Qaytaradi - fayl kaliti (Create'da PrescriptionFile).</summary>
    Task<string?> UploadPrescriptionAsync(Stream content, string fileName, CancellationToken ct = default);

    /// <summary>Bron retsepti faylini o'qiydi (eski Base64 yozuvlarni ham - ularni fayl xotirasiga ko'chiradi).</summary>
    Task<StoredFile?> GetPrescriptionAsync(long bookingId, CancellationToken ct = default);
    Task<List<BookingDto>> ListAsync(int? nurseId = null, CancellationToken ct = default);

    /// <summary>
    /// Foydalanuvchining o'z bronlari - uning telefon raqami bo'yicha, yangilari birinchi.
    /// includeAll = true (Admin) bo'lsa - barcha bronlar. O'chirilganlar hech qachon qaytmaydi.
    /// </summary>
    Task<List<GetListBronDto>> GetListBronAsync(long userId, bool includeAll = false, CancellationToken ct = default);

    /// <summary>Bronni o'chiradi (soft delete): IsDeleted = true, status saqlanadi. Bemordan yashiriladi, hisobotda qoladi.</summary>
    Task<BookingDto?> DeleteAsync(long id, CancellationToken ct = default);
    Task<BookingDto?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<BookingDto?> UpdateStatusAsync(long id, int? statusId, CancellationToken ct = default);

    /// <summary>Berilgan kun ("yyyy-MM-dd") tushumi. Bekor qilingan bronlar hisobga kirmaydi. Sana berilmasa - bugun.</summary>
    Task<BookingRevenueDto?> GetRevenueAsync(string? date, CancellationToken ct = default);

    /// <summary>
    /// Qabul paytida bemorga dori beradi: ombordan ayiradi va bronga yozadi. Faqat "Kelgan"/"Jarayonda" bronga.
    /// Qaytaradi - bronning yangilangan dorilar ro'yxati.
    /// </summary>
    Task<List<BookingMedicineDto>?> AddMedicineAsync(long bookingId, int medicineId, int quantity, CancellationToken ct = default);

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
}

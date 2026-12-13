using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

public interface IBookingService : IStatusGeneric
{
    Task<BookingDto?> CreateAsync(CreateBookingRequest request, CancellationToken ct = default);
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
}

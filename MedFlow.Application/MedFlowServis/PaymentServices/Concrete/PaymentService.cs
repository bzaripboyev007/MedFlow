using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.PaymentServices.Concrete;

public class PaymentService : StatusGenericHandler, IPaymentService
{
    private readonly IUnitOfWork _uow;
    private readonly PricingOptions _pricing;
    private readonly INotificationSender _notifications;

    public PaymentService(IUnitOfWork uow, IOptions<PricingOptions> pricing, INotificationSender notifications)
    {
        _uow = uow;
        _pricing = pricing.Value;
        _notifications = notifications;
    }

    public async Task<PaymentDto?> CreateForCourseAsync(long courseId, PaymentMethod method, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(method))
        {
            AddError("To'lov usuli noto'g'ri.");
            return null;
        }

        var course = await _uow.Courses.Query()
            .Include(c => c.ServiceType)
            .FirstOrDefaultAsync(c => c.Id == courseId, ct);

        if (course is null)
        {
            AddError($"{nameof(TreatmentCourse)} (Id={courseId}) topilmadi.");
            return null;
        }

        // Bekor qilingan kursda ham bajarilgan seanslar va berilgan dorilar uchun haq olinadi.
        var billable = course.Status == CourseStatus.Done
                       || (course.Status == CourseStatus.Cancelled && course.CompletedSessions > 0);
        if (!billable)
        {
            AddError("Kurs hali yakunlanmagan - to'lov faqat kurs 'Done' bo'lgach (yoki bajarilgan seansi bor bekor qilingan kurs uchun) yaratiladi.");
            return null;
        }

        // Faqat haqiqatda bajarilgan seanslar uchun haq olinadi ('Missed' seanslar hisobga kirmaydi).
        // Narx kurs ochilgan paytdagi (snapshot); eski kurslarda u yo'q - joriy narx olinadi.
        var serviceAmount = (course.PricePerSession ?? course.ServiceType.PricePerSession) * course.CompletedSessions;

        // Bemor shkafida dorixonadan olingan dori qolgan bo'lsa, u na omborda, na to'lovda bo'lib
        // "yo'qolib" qolardi. Boshqa ochiq kursi bo'lmasa - avval qoldiq hal qilinishi shart.
        if (await _uow.Payments.Query().AnyAsync(p => p.CourseId == courseId, ct))
        {
            AddError("Bu kurs uchun to'lov allaqachon yaratilgan.");
            return null;
        }

        var hasOtherOpenCourse = await _uow.Courses.Query()
            .AnyAsync(c => c.PatientId == course.PatientId
                           && c.Id != courseId
                           && (c.Status == CourseStatus.Pending || c.Status == CourseStatus.Active || c.Status == CourseStatus.Paused), ct);
        if (!hasOtherOpenCourse)
        {
            var hasLeftovers = await _uow.WalletEntries.Query()
                .AnyAsync(w => w.PatientId == course.PatientId && w.Source == WalletSource.Pharmacy && w.RemainingQty > 0, ct);
            if (hasLeftovers)
            {
                AddError("Avval bemor shkafidagi qoldiq dorilarni hal qiling: omborga qaytarish yoki bemorga berish (PatientWallet/SettleLeftovers).");
                return null;
            }
        }

        var issuedAmount = await _uow.MedicineIssues.Query()
            .Where(i => i.Session.CourseId == courseId)
            .SumAsync(i => i.PriceAtIssue, ct);

        // Kurs tugagach bemor olib ketgan qoldiq dorilar
        var leftoverAmount = await _uow.WalletEntries.Query()
            .Where(w => w.SettledCourseId == courseId && w.SettleAction == WalletLeftoverAction.GiveToPatient)
            .SumAsync(w => w.SettledQty * (w.SettledUnitPrice ?? 0m), ct);

        var medicineAmount = issuedAmount + leftoverAmount;

        // Transport haqi faqat hamshira haqiqatda uyga borgan (kamida bitta seans bajarilgan) bo'lsa.
        // Kurs uchun bir marta (bron esa har tashrif uchun) - bu klinika qoidasi; o'zgartirish kerak bo'lsa shu yerda.
        var transportAmount = course.LocationType == LocationType.Home && course.CompletedSessions > 0
            ? course.HomeVisitFee ?? _pricing.HomeVisitFee
            : 0m;

        var payment = new Payment
        {
            PatientId = course.PatientId,
            CourseId = course.Id,
            ServiceAmount = serviceAmount,
            MedicineAmount = medicineAmount,
            TransportAmount = transportAmount,
            TotalAmount = serviceAmount + medicineAmount + transportAmount,
            Method = method,
            PaidAt = DateTimeOffset.UtcNow
        };

        // "Allaqachon to'langanmi" tekshiruvi va yozish bitta qulf ostida: ikki marta bosilganda ikkinchisi
        // unikal indeksga urilib "Kutilmagan xatolik" (500) bermasin, tushunarli xabar olsin.
        var created = await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireRecordLockAsync("course-payment", courseId, ct);
            if (await _uow.Payments.Query().AnyAsync(p => p.CourseId == courseId, ct))
            {
                return false;
            }

            await _uow.Payments.AddAsync(payment, ct);
            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (!created)
        {
            AddError("Bu kurs uchun to'lov allaqachon yaratilgan.");
            return null;
        }

        await _notifications.NotifyPatientAsync(course.PatientId,
            $"🧾 To'lov cheki (kurs #{course.Id})\n" +
            $"Xizmat: {Money(payment.ServiceAmount)}\n" +
            $"Dorilar: {Money(payment.MedicineAmount)}\n" +
            (payment.TransportAmount > 0 ? $"Yo'l haqi: {Money(payment.TransportAmount)}\n" : "") +
            $"Jami: {Money(payment.TotalAmount)}", ct);

        return EntityProjection<Payment, PaymentDto>.Map(payment);
    }

    private static string Money(decimal value) =>
        value.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ') + " so'm";

    public async Task<PaymentDto?> GetByCourseAsync(long courseId, CancellationToken ct = default)
    {
        var payment = await _uow.Payments.Query().FirstOrDefaultAsync(p => p.CourseId == courseId, ct);
        if (payment is null)
        {
            AddError($"{nameof(Payment)} (CourseId={courseId}) topilmadi.");
            return null;
        }

        return EntityProjection<Payment, PaymentDto>.Map(payment);
    }

    public async Task<List<PaymentDto>> ListByPatientAsync(long patientId, CancellationToken ct = default)
    {
        return await _uow.Payments.Query()
            .Where(p => p.PatientId == patientId)
            .OrderByDescending(p => p.PaidAt)
            .ProjectTo<PaymentDto>()
            .ToListAsync(ct);
    }
}

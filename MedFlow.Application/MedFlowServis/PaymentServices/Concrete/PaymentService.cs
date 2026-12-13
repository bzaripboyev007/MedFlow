using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.PaymentServices.Concrete;

public class PaymentService : StatusGenericHandler, IPaymentService
{
    private readonly IUnitOfWork _uow;

    public PaymentService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    public async Task<PaymentDto?> CreateForCourseAsync(long courseId, PaymentMethod method, CancellationToken ct = default)
    {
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

        var alreadyPaid = await _uow.Payments.Query().AnyAsync(p => p.CourseId == courseId, ct);
        if (alreadyPaid)
        {
            AddError("Bu kurs uchun to'lov allaqachon yaratilgan.");
            return null;
        }

        // Faqat haqiqatda bajarilgan seanslar uchun haq olinadi ('Missed' seanslar hisobga kirmaydi).
        var serviceAmount = course.ServiceType.PricePerSession * course.CompletedSessions;

        var medicineAmount = await _uow.MedicineIssues.Query()
            .Where(i => i.Session.CourseId == courseId)
            .SumAsync(i => i.PriceAtIssue, ct);

        var transportAmount = course.LocationType == LocationType.Home ? PricingConstants.HomeVisitTransportFee : 0m;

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

        await _uow.Payments.AddAsync(payment, ct);
        await _uow.SaveChangesAsync(ct);

        return EntityProjection<Payment, PaymentDto>.Map(payment);
    }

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

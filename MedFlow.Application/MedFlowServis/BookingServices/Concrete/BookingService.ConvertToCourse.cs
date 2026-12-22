using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.CourseServices;
using MedFlow.Application.MedFlowServis.CourseServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

/// <summary>Bronni davolash kursiga aylantirish.</summary>
public partial class BookingService
{
    public async Task<CourseDto?> ConvertToCourseAsync(long bookingId, ConvertBookingToCourseRequest request, CancellationToken ct = default)
    {
        var booking = await _uow.Bookings.Query().FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null)
        {
            AddError($"{nameof(Booking)} (Id={bookingId}) topilmadi.");
            return null;
        }

        if (booking.ConvertedCourseId is not null)
        {
            AddError($"Bu bron allaqachon kursga aylantirilgan (kurs #{booking.ConvertedCourseId}).");
            return null;
        }

        // "Yangi" bron hali tasdiqlanmagan, bekor qilingani esa umuman kerak emas.
        if (booking.StatusId is not (StatusIdConst.ACCEPTED or StatusIdConst.EXECUTING or StatusIdConst.FINISHED))
        {
            AddError("Kursga faqat bemor kelgan (Kelgan / Jarayonda / Yakunlandi) bronni aylantirish mumkin.");
            return null;
        }

        // Retsept bron faylidan ko'chiriladi: kalit saqlangan bo'lishi kerak (eski Base64 emas).
        if (!BookingPrescription.IsStorageKey(booking.PrescriptionFile))
        {
            AddError("Bronda retsept yo'q. Kurs ochish uchun avval retseptni bronga yuklang.");
            return null;
        }

        var forms = PhoneNumberNormalizer.StorageForms(booking.Phone).Append(booking.Phone.Trim()).Distinct().ToArray();
        var name = booking.FullName.Trim();
        var isChild = string.Equals(booking.PatientType, "child", StringComparison.OrdinalIgnoreCase);

        // 1) bemor aniq ko'rsatilgan; 2) telefon (o'zi yoki ota-onasi) bo'yicha ism mos keladigan karta; 3) yangi karta.
        Patient? patient = null;
        if (request.PatientId is { } pid)
        {
            patient = await _uow.Patients.GetByIdAsync(pid, ct);
            if (patient is null)
            {
                AddError($"{nameof(Patient)} (Id={pid}) topilmadi.");
                return null;
            }
        }
        else
        {
            var candidates = await _uow.Patients.Query()
                .Include(p => p.Parent)
                .Where(p => (p.Phone != null && forms.Contains(p.Phone))
                            || (p.Parent != null && p.Parent.Phone != null && forms.Contains(p.Parent.Phone)))
                .ToListAsync(ct);
            patient = candidates.FirstOrDefault(p => string.Equals(p.FullName?.Trim(), name, StringComparison.OrdinalIgnoreCase));
        }

        if (patient is null)
        {
            if (request.BirthDate is not { } birth || DateOnly.FromDateTime(birth) >= ClinicClock.Today)
            {
                AddError("Bemor kartasi hali yo'q: yangi karta ochish uchun tug'ilgan sanani to'g'ri kiriting.");
                return null;
            }

            // Bola bemorning ota-onasi: shu raqam egasi bo'lgan katta bemor kartasi (bo'lsa).
            long? parentId = null;
            if (isChild)
            {
                parentId = await _uow.Patients.Query()
                    .Where(p => !p.IsChild && p.Phone != null && forms.Contains(p.Phone))
                    .Select(p => (long?)p.Id)
                    .FirstOrDefaultAsync(ct);
            }

            patient = new Patient
            {
                FullName = name,
                BirthDate = request.BirthDate!.Value.Date,
                Phone = PhoneNumberNormalizer.Normalize(booking.Phone),
                IsChild = isChild,
                ParentId = parentId,
                Allergies = string.IsNullOrWhiteSpace(request.Allergies) ? null : request.Allergies.Trim(),
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _uow.Patients.AddAsync(patient, ct);
            await _uow.SaveChangesAsync(ct);
        }

        // Shu fayl uchun retsept allaqachon ochilgan bo'lsa (oldingi urinish yarim qolgan) - qayta yaratilmaydi.
        var prescription = await _uow.Prescriptions.Query()
            .FirstOrDefaultAsync(p => p.PatientId == patient.Id && p.FileUrl == booking.PrescriptionFile, ct);
        if (prescription is null)
        {
            prescription = new Prescription
            {
                PatientId = patient.Id,
                FileUrl = booking.PrescriptionFile,
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _uow.Prescriptions.AddAsync(prescription, ct);
        }

        // Bron hamshirasi retseptni ko'rgan - tasdiqlangan deb belgilanadi.
        prescription.VerifiedByNurseId ??= booking.NurseId;
        prescription.VerifiedAt ??= DateTimeOffset.UtcNow;
        await _uow.SaveChangesAsync(ct);

        var isHome = string.Equals(booking.ServiceType, "home", StringComparison.OrdinalIgnoreCase);
        var course = await _courses.CreateAsync(new CreateCourseRequest
        {
            PatientId = patient.Id,
            PrescriptionId = prescription.Id,
            ServiceTypeId = request.ServiceTypeId,
            LocationType = isHome ? Domain.Enums.LocationType.Home : Domain.Enums.LocationType.Clinic,
            Address = isHome ? booking.Address : null,
            DurationDays = request.DurationDays,
            TimesPerDay = request.TimesPerDay,
            PreferredTimes = request.PreferredTimes,
            StartDate = request.StartDate,
            DesiredNurseGender = null,
            AssignmentMode = Domain.Enums.AssignmentMode.Manual,
            RequestedNurseId = booking.NurseId
        }, ct: ct);

        if (!_courses.IsValid || course is null)
        {
            CombineStatuses(_courses);
            return null;
        }

        booking.PatientId = patient.Id;
        booking.ConvertedCourseId = course.Id;
        _uow.Bookings.Update(booking);
        await _uow.SaveChangesAsync(ct);

        // Bron yakunlanadi (bemorga chek ketadi); dashboard bronni ham, kursni ham ikki marta sanamaydi.
        if (booking.StatusId != StatusIdConst.FINISHED)
        {
            await UpdateStatusAsync(booking.Id, StatusIdConst.FINISHED, allowAnyTransition: true, ct: ct);
        }

        return course;
    }
}

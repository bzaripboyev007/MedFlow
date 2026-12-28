using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.SessionServices.Concrete;

/// <summary>Hamshiraning bir kunlik ro'yxati.</summary>
public partial class SessionService
{
    public async Task<List<NurseDayItemDto>> GetNurseDayAsync(int nurseId, DateOnly day, CancellationToken ct = default)
    {
        var from = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = from.AddDays(1);

        var sessions = await _uow.Sessions.Query()
            .Where(s => s.NurseId == nurseId && s.ScheduledAt >= from && s.ScheduledAt < to
                        && s.Status != SessionStatus.Cancelled)
            .Select(s => new
            {
                s.Id,
                s.CourseId,
                s.ScheduledAt,
                s.SeqNo,
                s.Course.TotalSessions,
                s.Status,
                PatientName = s.Course.Patient.FullName,
                Phone = s.Course.Patient.Phone ?? (s.Course.Patient.Parent != null ? s.Course.Patient.Parent.Phone : null),
                s.Course.Patient.Allergies,
                IsHome = s.Course.LocationType == LocationType.Home,
                s.Course.Address
            })
            .ToListAsync(ct);

        var dayText = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var bookings = await _uow.Bookings.Query()
            .Where(b => b.NurseId == nurseId && !b.IsDeleted && b.BookingDate == dayText
                        && b.StatusId != StatusIdConst.CANCELED)
            .Select(b => new
            {
                b.Id,
                b.BookingTime,
                Status = b.StatusId == StatusIdConst.CREATED && b.NurseConfirmedAt != null
                    ? StatusIdConst.NurseConfirmedName
                    : b.Status != null ? b.Status.NameUz : "",
                b.FullName,
                b.Phone,
                IsHome = b.ServiceType == BookingConstants.ServiceTypeHome,
                b.Address,
                b.Landmark
            })
            .ToListAsync(ct);

        // Bronlarda bemor kartasi bog'lanmagan - allergiyani telefon/ism bo'yicha topamiz (hammasi bitta so'rovda)
        var allergyByKey = await BookingAllergyLookup.FindManyAsync(_uow, bookings.Select(b => ((string?)b.Phone, (string?)b.FullName)), ct);
        var bookingAllergies = bookings.ToDictionary(
            b => b.Id,
            b => allergyByKey.GetValueOrDefault(BookingAllergyLookup.Key(b.Phone, b.FullName)));

        var items = sessions
            .Select(s => new NurseDayItemDto
            {
                Kind = "session",
                Id = s.Id,
                CourseId = s.CourseId,
                Time = s.ScheduledAt.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                Progress = $"{s.SeqNo}/{s.TotalSessions}",
                Status = s.Status.ToString(),
                PatientName = s.PatientName,
                PatientPhone = s.Phone,
                Allergies = s.Allergies,
                IsHome = s.IsHome,
                Address = s.IsHome ? s.Address : null
            })
            .Concat(bookings.Select(b => new NurseDayItemDto
            {
                Kind = "booking",
                Id = b.Id,
                Time = b.BookingTime,
                Status = b.Status,
                PatientName = b.FullName,
                PatientPhone = b.Phone,
                IsHome = b.IsHome,
                Address = b.Address,
                Landmark = b.Landmark,
                Allergies = bookingAllergies[b.Id]
            }))
            .OrderBy(i => i.Time, StringComparer.Ordinal)
            .ToList();

        foreach (var item in items.Where(i => i.IsHome && !string.IsNullOrWhiteSpace(i.Address)))
        {
            item.MapUrl = $"https://yandex.uz/maps/?text={Uri.EscapeDataString(item.Address!)}";
        }

        return items;
    }
}

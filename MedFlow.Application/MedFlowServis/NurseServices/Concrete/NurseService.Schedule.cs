using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.NurseServices.Concrete;

/// <summary>Hamshira ish jadvali, ta'tillar va band vaqtlari.</summary>
public partial class NurseService
{
    public async Task<List<BusySlotDto>> GetAvailabilityAsync(int nurseId, DateTime date, CancellationToken ct = default)
    {
        var nurse = await _uow.Nurses.GetByIdAsync(nurseId, ct);
        if (nurse is null)
        {
            AddError($"{nameof(Nurse)} (Id={nurseId}) topilmadi.");
            return new List<BusySlotDto>();
        }

        // Ilgari bu yerda faqat seanslar hisobga olinardi, shuning uchun band bronli vaqt
        // ommaviy endpoint orqali "bo'sh" deb qaytarilardi (X-8 ning qolgan qismi).
        // Endi band vaqtlar yagona manbadan (NurseAvailabilityService) olinadi: seans + faol bron.
        var busySlots = await _availability.GetBusySlotsAsync(nurseId, date, ct);

        return busySlots
            .Select(slot => new BusySlotDto { From = slot.From, To = slot.To })
            .ToList();
    }

    public async Task<NurseScheduleResultDto?> GetScheduleAsync(int nurseId, CancellationToken ct = default)
    {
        if (!await NurseExistsAsync(nurseId, ct))
        {
            return null;
        }

        return await BuildScheduleResultAsync(nurseId, new List<string>(), ct);
    }

    public async Task<NurseScheduleResultDto?> SetScheduleAsync(int nurseId, SetNurseScheduleRequest request, CancellationToken ct = default)
    {
        if (!await NurseExistsAsync(nurseId, ct))
        {
            return null;
        }

        var days = request.Days ?? new List<NurseScheduleDayDto>();
        var parsed = new List<NurseWorkSchedule>();
        foreach (var day in days)
        {
            if (day.DayOfWeek is < 1 or > 7)
            {
                AddError("Hafta kuni 1 (dushanba) dan 7 (yakshanba) gacha bo'lishi kerak.");
                return null;
            }

            if (!TryParseMinutes(day.Start, out var start) || !TryParseMinutes(day.End, out var end))
            {
                AddError("Ish vaqti 'HH:mm' formatida bo'lishi kerak (masalan 09:00).");
                return null;
            }

            if (end - start < SchedulingConstants.DefaultSessionDurationMinutes)
            {
                AddError($"Ish vaqti tugashi boshlanishidan kamida {SchedulingConstants.DefaultSessionDurationMinutes} daqiqa keyin bo'lishi kerak.");
                return null;
            }

            parsed.Add(new NurseWorkSchedule { NurseId = nurseId, DayOfWeek = day.DayOfWeek, StartMinutes = start, EndMinutes = end });
        }

        if (parsed.Select(p => p.DayOfWeek).Distinct().Count() != parsed.Count)
        {
            AddError("Bir hafta kuni ikki marta berilgan.");
            return null;
        }

        var existing = await _uow.NurseWorkSchedules.Query().Where(w => w.NurseId == nurseId).ToListAsync(ct);
        foreach (var row in existing)
        {
            _uow.NurseWorkSchedules.Remove(row);
        }

        foreach (var row in parsed)
        {
            await _uow.NurseWorkSchedules.AddAsync(row, ct);
        }

        await _uow.SaveChangesAsync(ct);

        var conflicts = await FindConflictsAsync(nurseId, ClinicClock.Today, null, ct);
        return await BuildScheduleResultAsync(nurseId, conflicts, ct);
    }

    public async Task<NurseScheduleResultDto?> AddLeaveAsync(int nurseId, AddNurseLeaveRequest request, CancellationToken ct = default)
    {
        if (!await NurseExistsAsync(nurseId, ct))
        {
            return null;
        }

        if (!TryParseDate(request.FromDate, out var from) || !TryParseDate(request.ToDate, out var to))
        {
            AddError("Sana 'yyyy-MM-dd' formatida bo'lishi kerak.");
            return null;
        }

        if (to < from)
        {
            AddError("Ta'til tugash sanasi boshlanishidan oldin bo'lishi mumkin emas.");
            return null;
        }

        var fromDt = from.ToDateTime(TimeOnly.MinValue);
        var toDt = to.ToDateTime(TimeOnly.MinValue);
        if (await _uow.NurseLeaves.Query().AnyAsync(l => l.NurseId == nurseId && l.FromDate <= toDt && l.ToDate >= fromDt, ct))
        {
            AddError("Bu oraliq hamshiraning boshqa ta'tili bilan ustma-ust tushadi.");
            return null;
        }

        await _uow.NurseLeaves.AddAsync(new NurseLeave
        {
            NurseId = nurseId,
            FromDate = fromDt,
            ToDate = toDt,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        }, ct);
        await _uow.SaveChangesAsync(ct);

        var conflicts = await FindConflictsAsync(nurseId, from, to, ct);
        return await BuildScheduleResultAsync(nurseId, conflicts, ct);
    }

    public async Task<NurseScheduleResultDto?> DeleteLeaveAsync(int leaveId, CancellationToken ct = default)
    {
        var leave = await _uow.NurseLeaves.GetByIdAsync(leaveId, ct);
        if (leave is null)
        {
            AddError($"{nameof(NurseLeave)} (Id={leaveId}) topilmadi.");
            return null;
        }

        _uow.NurseLeaves.Remove(leave);
        await _uow.SaveChangesAsync(ct);

        return await BuildScheduleResultAsync(leave.NurseId, new List<string>(), ct);
    }

    public async Task<NurseAvailabilityServices.NurseDayInfo?> GetDayInfoAsync(int nurseId, DateOnly day, CancellationToken ct = default)
    {
        if (!await NurseExistsAsync(nurseId, ct))
        {
            return null;
        }

        return await _availability.GetDayInfoAsync(nurseId, day, ct);
    }

    private async Task<bool> NurseExistsAsync(int nurseId, CancellationToken ct)
    {
        if (await _uow.Nurses.Query().AnyAsync(n => n.Id == nurseId, ct))
        {
            return true;
        }

        AddError($"{nameof(Nurse)} (Id={nurseId}) topilmadi.");
        return false;
    }

    private async Task<NurseScheduleResultDto> BuildScheduleResultAsync(int nurseId, List<string> conflicts, CancellationToken ct)
    {
        var today = ClinicClock.Today.ToDateTime(TimeOnly.MinValue);

        var schedule = await _uow.NurseWorkSchedules.Query()
            .Where(w => w.NurseId == nurseId)
            .OrderBy(w => w.DayOfWeek)
            .ToListAsync(ct);

        var leaves = await _uow.NurseLeaves.Query()
            .Where(l => l.NurseId == nurseId && l.ToDate >= today)
            .OrderBy(l => l.FromDate)
            .ToListAsync(ct);

        return new NurseScheduleResultDto
        {
            Schedule = schedule.Select(w => new NurseScheduleDayDto
            {
                DayOfWeek = w.DayOfWeek,
                Start = NurseAvailabilityService.FormatMinutes(w.StartMinutes),
                End = NurseAvailabilityService.FormatMinutes(w.EndMinutes)
            }).ToList(),
            Leaves = leaves.Select(l => new NurseLeaveDto
            {
                Id = l.Id,
                FromDate = l.FromDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                ToDate = l.ToDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                Reason = l.Reason
            }).ToList(),
            Conflicts = conflicts
        };
    }

    /// <summary>
    /// [from, to] oralig'idagi (to = null - cheksiz) faol bron va kutilayotgan seanslardan endi hamshira
    /// ishlamaydigan vaqtga tushganlari. Avtomatik ko'chirilmaydi - admin bemor bilan kelishadi.
    /// </summary>
    private async Task<List<string>> FindConflictsAsync(int nurseId, DateOnly from, DateOnly? to, CancellationToken ct)
    {
        var result = new List<string>();
        // Faol bronlar soni kichik - sana matnini xotirada solishtiramiz
        var bookings = await _uow.Bookings.Query()
            .Where(b => b.NurseId == nurseId && !b.IsDeleted
                        && StatusIdConst.ActiveBookingStatuses.Contains(b.StatusId))
            .Select(b => new { b.Id, b.FullName, b.Phone, b.BookingDate, b.BookingTime })
            .ToListAsync(ct);

        foreach (var b in bookings)
        {
            if (DateOnly.TryParseExact(b.BookingDate, "yyyy-MM-dd", out var d)
                && d >= from && (to is null || d <= to)
                && TimeOnly.TryParseExact(b.BookingTime, "HH:mm", out var t)
                && await _availability.GetWorkTimeProblemAsync(nurseId, new[] { new DateTimeOffset(d.ToDateTime(t), TimeSpan.Zero) }, ct) is not null)
            {
                result.Add($"Bron {b.Id}: {b.FullName} ({b.Phone}), {b.BookingDate} {b.BookingTime}");
            }
        }

        var fromDt = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        DateTimeOffset? toDt = to is { } t2 ? new DateTimeOffset(t2.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(1) : null;
        var sessions = await _uow.Sessions.Query()
            .Where(s => s.NurseId == nurseId && s.Status == SessionStatus.Pending
                        && s.ScheduledAt >= fromDt && (toDt == null || s.ScheduledAt < toDt))
            .Select(s => new { s.Id, s.CourseId, s.ScheduledAt, s.Course.Patient.FullName })
            .ToListAsync(ct);

        foreach (var s in sessions)
        {
            if (await _availability.GetWorkTimeProblemAsync(nurseId, new[] { s.ScheduledAt }, ct) is not null)
            {
                result.Add($"Kurs {s.CourseId} seansi: {s.FullName}, {s.ScheduledAt:yyyy-MM-dd HH:mm}");
            }
        }

        return result;
    }

    private static bool TryParseMinutes(string? value, out int minutes)
    {
        minutes = 0;
        if (value == "24:00")
        {
            minutes = 1440;
            return true;
        }

        if (!TimeOnly.TryParseExact(value?.Trim(), "HH:mm", out var time))
        {
            return false;
        }

        minutes = time.Hour * 60 + time.Minute;
        return true;
    }

    private static bool TryParseDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value?.Trim(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out date);
}

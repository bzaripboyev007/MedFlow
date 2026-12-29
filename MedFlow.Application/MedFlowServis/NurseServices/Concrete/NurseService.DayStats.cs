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

/// <summary>Admin paneli: hamshiralarning bir kunlik ishi.</summary>
public partial class NurseService
{
    public async Task<List<NurseTodayStatDto>> GetDayStatsAsync(DateOnly day, CancellationToken ct = default)
    {
        var dayStr = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var wallFrom = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var wallTo = wallFrom.AddDays(1);

        var nurses = await _uow.Nurses.Query()
            .Where(n => n.IsActive)
            .OrderBy(n => n.FullName)
            .Select(n => new { n.Id, n.FullName, n.Type, n.Rating, n.Gender })
            .ToListAsync(ct);

        var bookings = await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.BookingDate == dayStr && b.StatusId != StatusIdConst.CANCELED)
            .Select(b => new { b.NurseId, b.StatusId, b.ArrivedAt, b.StartedAt, b.FinishedAt })
            .ToListAsync(ct);

        var sessions = await _uow.Sessions.Query()
            .Where(s => s.ScheduledAt >= wallFrom && s.ScheduledAt < wallTo
                        && s.Status != SessionStatus.Cancelled && s.Status != SessionStatus.Rescheduled)
            .Select(s => new { s.NurseId, s.Status, s.ActualStartAt, s.ActualEndAt })
            .ToListAsync(ct);

        // Bron va seansni bitta ko'rinishga keltiramiz: (qabul qilinganmi, yakunlanganmi, kutilyaptimi, hozir ishdami, boshlanish, tugash)
        var visits = bookings.Select(b => new
            {
                b.NurseId,
                Received = StatusIdConst.VisitedBookingStatuses.Contains(b.StatusId),
                Finished = b.StatusId == StatusIdConst.FINISHED,
                Waiting = b.StatusId == StatusIdConst.CREATED,
                Busy = b.StatusId == StatusIdConst.ACCEPTED || b.StatusId == StatusIdConst.EXECUTING,
                Start = b.StartedAt ?? b.ArrivedAt,
                End = b.FinishedAt
            })
            .Concat(sessions.Select(s => new
            {
                s.NurseId,
                Received = s.Status is SessionStatus.Arrived or SessionStatus.InProgress or SessionStatus.Done,
                Finished = s.Status == SessionStatus.Done,
                Waiting = s.Status == SessionStatus.Pending,
                Busy = s.Status is SessionStatus.Arrived or SessionStatus.InProgress,
                Start = s.ActualStartAt,
                End = s.ActualEndAt
            }))
            .ToList();

        static string? Hm(DateTimeOffset? t) => t?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        return nurses.Select(n =>
        {
            var mine = visits.Where(v => v.NurseId == n.Id).ToList();
            var worked = mine
                .Where(v => v.Start != null && v.End != null && v.End > v.Start)
                .Sum(v => (v.End!.Value - v.Start!.Value).TotalMinutes);
            return new NurseTodayStatDto
            {
                NurseId = n.Id,
                FullName = n.FullName,
                Type = n.Type.ToString(),
                Rating = n.Rating,
                Planned = mine.Count,
                Received = mine.Count(v => v.Received),
                Finished = mine.Count(v => v.Finished),
                Waiting = mine.Count(v => v.Waiting),
                WorkedMinutes = (int)Math.Round(worked),
                FirstStart = Hm(mine.Where(v => v.Start != null).Select(v => v.Start).Min()),
                LastEnd = Hm(mine.Where(v => v.End != null).Select(v => v.End).Max()),
                BusyNow = day == ClinicClock.Today && mine.Any(v => v.Busy),
                IsOnline = NursePresence.IsOnline(n.Id),
                Gender = n.Gender?.ToString()
            };
        }).ToList();
    }
}

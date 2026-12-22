using System.Globalization;
using System.Text;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Application.MedFlowServis.ReminderServices.Concrete;

public class ReminderService : IReminderService
{
    private const string DateFormat = "yyyy-MM-dd";
    private static readonly TimeSpan MinChangeNotice = TimeSpan.FromMinutes(SchedulingConstants.MinPatientChangeNoticeMinutes);
    private static readonly IReadOnlyList<IReadOnlyList<NotificationButton>> NoButtons = Array.Empty<IReadOnlyList<NotificationButton>>();
    private const string TooLateToChangeNote = "\nO'zgartirish yoki bekor qilish uchun klinikaga qo'ng'iroq qiling.";

    private readonly IUnitOfWork _uow;
    private readonly INotificationSender _notifications;

    public ReminderService(IUnitOfWork uow, INotificationSender notifications)
    {
        _uow = uow;
        _notifications = notifications;
    }

    public async Task<int> SendUpcomingVisitRemindersAsync(TimeSpan lead, CancellationToken ct = default)
    {
        var now = ClinicClock.Now;
        var until = now.Add(lead);
        var sent = 0;

        // 1) Kurs seanslari ("devor soati" bilan saqlanadi - ClinicClock.Now bilan solishtiriladi)
        var sessions = await _uow.Sessions.Query()
            .Include(s => s.Nurse)
            .Include(s => s.Course)
            .Where(s => s.Status == SessionStatus.Pending
                        && s.ReminderSentAt == null
                        && s.ScheduledAt > now
                        && s.ScheduledAt <= until
                        && s.Course.Status != CourseStatus.Paused
                        && s.Course.Status != CourseStatus.Cancelled)
            .ToListAsync(ct);

        foreach (var session in sessions)
        {
            var place = session.Course.LocationType == LocationType.Home
                ? $"Hamshira uyingizga keladi: {session.Course.Address}"
                : "Iltimos, klinikaga keling.";

            // 45 daqiqadan kam qolgan bo'lsa tugma baribir rad etiladi - uni ko'rsatmaymiz
            var canPostpone = session.ScheduledAt - now >= MinChangeNotice;
            await _notifications.NotifyPatientAsync(session.Course.PatientId,
                $"⏰ Eslatma: bugun {session.ScheduledAt:HH:mm} da muolaja ({session.SeqNo}/{session.Course.TotalSessions}).\n" +
                $"Hamshira: {session.Nurse.FullName}\n{place}" +
                (canPostpone ? "" : TooLateToChangeNote),
                canPostpone
                    ? new[] { new[] { new NotificationButton("🔁 Ko'chirish", $"{TelegramActions.PostponeSession}:{session.Id}") } }
                    : NoButtons, ct);

            session.ReminderSentAt = DateTimeOffset.UtcNow;
            _uow.Sessions.Update(session);
            sent++;
        }

        // 2) Onlayn bronlar: sana/vaqt matn ko'rinishida - bugungi/ertangi bronlarni olib, vaqtni xotirada tekshiramiz
        var days = new[]
        {
            now.ToString(DateFormat, CultureInfo.InvariantCulture),
            until.ToString(DateFormat, CultureInfo.InvariantCulture)
        };
        var bookings = await _uow.Bookings.Query()
            .Include(b => b.Nurse)
            .Where(b => !b.IsDeleted
                        && b.ReminderSentAt == null
                        && (b.StatusId == StatusIdConst.CREATED || b.StatusId == StatusIdConst.ACCEPTED)
                        && days.Contains(b.BookingDate))
            .ToListAsync(ct);

        foreach (var booking in bookings)
        {
            if (!TryGetBookingStart(booking.BookingDate, booking.BookingTime, out var start) || start <= now || start > until)
            {
                continue;
            }

            var place = booking.ServiceType == BookingConstants.ServiceTypeHome
                ? $"Hamshira uyingizga keladi: {booking.Address}"
                : "Iltimos, klinikaga keling.";

            var canCancel = start - now >= MinChangeNotice;
            await _notifications.NotifyPhoneAsync(booking.Phone,
                $"⏰ Eslatma: bugun {booking.BookingTime} da tashrif (bron #{booking.Id}).\n" +
                $"Hamshira: {booking.Nurse?.FullName}\n{place}" +
                (canCancel ? "" : TooLateToChangeNote),
                canCancel
                    ? new[] { new[] { new NotificationButton("❌ Bekor qilish", $"{TelegramActions.CancelBooking}:{booking.Id}") } }
                    : NoButtons, ct);

            booking.ReminderSentAt = DateTimeOffset.UtcNow;
            _uow.Bookings.Update(booking);
            sent++;
        }

        if (sent > 0)
        {
            await _uow.SaveChangesAsync(ct);
        }

        return sent;
    }

    public async Task<int> SendNurseDailyAgendaAsync(CancellationToken ct = default)
    {
        var today = ClinicClock.Today;
        var dayText = today.ToString(DateFormat, CultureInfo.InvariantCulture);
        var from = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = from.AddDays(1);

        var sessions = (await _uow.Sessions.Query()
                .Where(s => s.ScheduledAt >= from && s.ScheduledAt < to && s.Status == SessionStatus.Pending)
                .Select(s => new
                {
                    s.NurseId,
                    s.ScheduledAt,
                    s.Course.Patient.FullName,
                    IsHome = s.Course.LocationType == LocationType.Home,
                    s.Course.Address
                })
                .ToListAsync(ct))
            .Select(s => new AgendaItem(s.NurseId, s.ScheduledAt.ToString("HH:mm", CultureInfo.InvariantCulture), s.FullName, s.IsHome, s.Address));

        var bookings = await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.BookingDate == dayText && StatusIdConst.ActiveBookingStatuses.Contains(b.StatusId))
            .Select(b => new AgendaItem(
                b.NurseId,
                b.BookingTime,
                b.FullName,
                b.ServiceType == BookingConstants.ServiceTypeHome,
                b.Address))
            .ToListAsync(ct);

        var byNurse = sessions.Concat(bookings).GroupBy(i => i.NurseId).ToList();
        foreach (var group in byNurse)
        {
            var items = group.OrderBy(i => i.Time, StringComparer.Ordinal).ToList();
            var text = new StringBuilder($"☀️ Xayrli tong! Bugun {items.Count} ta tashrif:\n");
            foreach (var item in items)
            {
                text.Append($"{item.Time} — {item.PatientName} ")
                    .Append(item.IsHome ? $"(uyda: {item.Address})" : "(klinika)")
                    .Append('\n');
            }

            await _notifications.NotifyNurseAsync(group.Key, text.ToString().TrimEnd(), ct);
        }

        return byNurse.Count;
    }

    public async Task<bool> SendAdminStockDigestAsync(CancellationToken ct = default)
    {
        var soon = ClinicClock.Today.AddDays(SchedulingConstants.ExpirySoonThresholdDays).ToDateTime(TimeOnly.MinValue);

        // Qoldiq - berish mumkin bo'lgan (muddati o'tmagan) partiyalar bo'yicha: muddati o'tgan dori
        // javonda tursa ham "bor" deb hisoblanmaydi.
        var today = ClinicClock.Today.ToDateTime(TimeOnly.MinValue);
        var batches = _uow.MedicineBatches.Query();
        var medicines = await _uow.Medicines.Query()
            .Select(m => new
            {
                m.Name,
                StockQty = batches.Where(b => b.MedicineId == m.Id && b.RemainingQty > 0 && b.ExpiryDate >= today)
                    .Sum(b => (int?)b.RemainingQty) ?? 0,
                m.MinStockLevel,
                m.ExpiryDate
            })
            .Where(m => m.StockQty <= m.MinStockLevel || m.ExpiryDate <= soon)
            .OrderBy(m => m.Name)
            .ToListAsync(ct);

        if (medicines.Count == 0)
        {
            return false;
        }

        var text = new StringBuilder("💊 Apteka holati:\n");
        foreach (var m in medicines.Where(m => m.StockQty <= m.MinStockLevel))
        {
            text.Append($"• {m.Name}: {m.StockQty} ta yaroqli qoldi (minimum {m.MinStockLevel})\n");
        }

        foreach (var m in medicines.Where(m => m.ExpiryDate <= soon))
        {
            text.Append($"• {m.Name}: muddati {m.ExpiryDate:dd.MM.yyyy}\n");
        }

        await _notifications.NotifyAdminsAsync(text.ToString().TrimEnd(), ct);
        return true;
    }

    private static bool TryGetBookingStart(string date, string time, out DateTimeOffset start)
    {
        start = default;
        if (!DateOnly.TryParseExact(date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            || !TimeOnly.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
        {
            return false;
        }

        start = new DateTimeOffset(d.ToDateTime(t), TimeSpan.Zero);
        return true;
    }

    private sealed record AgendaItem(int NurseId, string Time, string PatientName, bool IsHome, string? Address);
}

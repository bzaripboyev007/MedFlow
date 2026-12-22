using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MedFlow.DataLayer.Repository.Persistence.Interceptors;

/// <summary>
/// SaveChanges paytida pul/dori/holat bilan bog'liq entity'lardagi o'zgarishlarni ADM.AUDIT_LOGS ga yozadi.
/// O'zgarishlar saqlashdan OLDIN olinadi (keyin eski qiymatlar yo'qoladi), yangi qo'shilganlarning ID'si esa
/// saqlashdan KEYIN ma'lum bo'ladi - shuning uchun loglar ikkinchi, kichik SaveChanges bilan yoziladi.
/// Scoped: har DbContext uchun alohida nusxa.
/// </summary>
public class AuditInterceptor : SaveChangesInterceptor
{
    // Hamma narsani yozish bazani to'ldiradi - faqat muhim entity'lar
    private static readonly HashSet<Type> Audited = new()
    {
        typeof(Medicine), typeof(MedicineBatch), typeof(MedicineIssue), typeof(PatientMedicineWallet),
        typeof(Payment), typeof(BookingPayment),
        typeof(Booking), typeof(BookingMedicine),
        typeof(TreatmentCourse), typeof(Session),
        typeof(Nurse), typeof(NurseWorkSchedule), typeof(NurseLeave), typeof(NurseFeedback),
        typeof(Patient), typeof(User), typeof(ServiceType),
    };

    // Maxfiy yoki "shovqin" maydonlar - logga tushmaydi
    private static readonly HashSet<string> IgnoredProps = new()
    {
        "PasswordHash", "Version", "ReminderSentAt", "PrescriptionUrl",
        "FailedLoginCount", "LockedUntil", "LastLoginAt",
        // Sessiya belgisi JWT ichida tekshiriladi - parol hash kabi maxfiy
        "SecurityStamp",
    };

    private const int MaxStringLength = 300;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly ICurrentUser _currentUser;
    private List<Pending> _pending = new();
    private bool _writingLogs;

    public AuditInterceptor(ICurrentUser currentUser) => _currentUser = currentUser;

    private sealed record Pending(EntityEntry Entry, string Action, Dictionary<string, AuditChange> Changes);

    public sealed class AuditChange
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public object? Old { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public object? New { get; set; }
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        var context = eventData.Context;
        if (context is not null && AddLogs(context))
        {
            _writingLogs = true;
            try { context.SaveChanges(); }
            finally { _writingLogs = false; }
        }

        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        var context = eventData.Context;
        if (context is not null && AddLogs(context))
        {
            _writingLogs = true;
            try { await context.SaveChangesAsync(cancellationToken); }
            finally { _writingLogs = false; }
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _pending = new();
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _pending = new();
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private void Collect(DbContext? context)
    {
        if (context is null || _writingLogs) return;

        _pending = new();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (!Audited.Contains(entry.Metadata.ClrType)) continue;

            var changes = new Dictionary<string, AuditChange>();
            foreach (var prop in entry.Properties)
            {
                var name = prop.Metadata.Name;
                if (IgnoredProps.Contains(name)) continue;

                switch (entry.State)
                {
                    case EntityState.Modified:
                        if (!prop.IsModified || Equals(prop.OriginalValue, prop.CurrentValue)) continue;
                        changes[name] = new AuditChange { Old = Clean(prop.OriginalValue), New = Clean(prop.CurrentValue) };
                        break;
                    case EntityState.Deleted:
                        changes[name] = new AuditChange { Old = Clean(prop.OriginalValue) };
                        break;
                    // Added: qiymatlar (va ID) saqlashdan keyin olinadi
                }
            }

            // Faqat e'tiborsiz maydonlar o'zgargan bo'lsa (masalan ReminderSentAt) - yozmaymiz
            if (entry.State == EntityState.Modified && changes.Count == 0) continue;

            _pending.Add(new Pending(entry, entry.State.ToString(), changes));
        }
    }

    /// <summary>Saqlashdan keyin: log yozuvlarini context'ga qo'shadi. Qo'shilgan bo'lsa true.</summary>
    private bool AddLogs(DbContext context)
    {
        if (_writingLogs || _pending.Count == 0) return false;

        var userId = _currentUser.UserId;
        var now = DateTimeOffset.UtcNow;
        var logs = new List<AuditLog>(_pending.Count);

        foreach (var p in _pending)
        {
            if (p.Action == nameof(EntityState.Added))
            {
                foreach (var prop in p.Entry.Properties)
                {
                    if (IgnoredProps.Contains(prop.Metadata.Name)) continue;
                    var value = Clean(prop.CurrentValue);
                    if (value is not null) p.Changes[prop.Metadata.Name] = new AuditChange { New = value };
                }
            }

            var key = p.Entry.Metadata.FindPrimaryKey();
            var entityId = key is null
                ? "?"
                : string.Join(",", key.Properties.Select(k => p.Entry.Property(k.Name).CurrentValue ?? p.Entry.Property(k.Name).OriginalValue));

            logs.Add(new AuditLog
            {
                UserId = userId,
                Entity = p.Entry.Metadata.ClrType.Name,
                EntityId = entityId.Length > 50 ? entityId[..50] : entityId,
                Action = p.Action,
                Changes = JsonSerializer.Serialize(p.Changes, JsonOptions),
                CreatedAt = now,
            });
        }

        _pending = new();
        context.Set<AuditLog>().AddRange(logs);
        return true;
    }

    private static object? Clean(object? value) => value switch
    {
        string s when s.Length > MaxStringLength => s[..MaxStringLength] + "…",
        byte[] => "(binary)",
        _ => value,
    };
}

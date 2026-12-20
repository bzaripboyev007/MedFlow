using MedFlow.Application.Common;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MedFlow.DataLayer.Repository.Persistence.Interceptors;

/// <summary>
/// User.SecurityStamp yoki Nurse.IsActive o'zgarsa - saqlash muvaffaqiyatli tugagach AuthStampCache tozalanadi.
/// Saqlashdan oldin tozalansa, parallel so'rov eski qiymatni qayta keshlab qo'yishi mumkin edi.
/// </summary>
public class AuthCacheInvalidationInterceptor : SaveChangesInterceptor
{
    private readonly List<long> _users = new();
    private bool _nurseActivityChanged;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Flush();
        return base.SavedChanges(eventData, result);
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Flush();
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    private void Collect(DbContext? context)
    {
        if (context is null) return;

        foreach (var entry in context.ChangeTracker.Entries<User>())
        {
            if (entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified && entry.Property(u => u.SecurityStamp).IsModified))
            {
                _users.Add(entry.Entity.Id);
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<Nurse>())
        {
            if (entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified && entry.Property(n => n.IsActive).IsModified))
            {
                _nurseActivityChanged = true;
            }
        }
    }

    private void Flush()
    {
        foreach (var id in _users) AuthStampCache.Invalidate(id);
        if (_nurseActivityChanged) AuthStampCache.Clear();
        _users.Clear();
        _nurseActivityChanged = false;
    }
}

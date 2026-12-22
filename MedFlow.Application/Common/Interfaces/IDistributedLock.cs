namespace MedFlow.Application.Common.Interfaces;

/// <summary>
/// Bir nechta API nusxasi orasida "faqat bittasi bajarsin" qulfi (PostgreSQL session advisory lock).
/// Qulf qaytarilgan obyekt yopilguncha (yoki baza ulanishi uzilguncha) ushlab turiladi.
/// </summary>
public interface IDistributedLock
{
    /// <summary>Qulf bo'sh bo'lsa oladi, band bo'lsa null qaytaradi (kutmaydi).</summary>
    Task<IHeldLock?> TryAcquireAsync(string name, CancellationToken ct = default);
}

public interface IHeldLock : IAsyncDisposable
{
    /// <summary>Qulf hali ham bizdami (ulanish uzilsa PostgreSQL uni bo'shatadi).</summary>
    Task<bool> IsHeldAsync(CancellationToken ct = default);
}

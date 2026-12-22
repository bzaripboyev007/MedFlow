using MedFlow.Application.Common.Interfaces;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.DataLayer.Repository;

/// <summary>To'g'ridan-to'g'ri SQL: so'rovning o'z DbContext kuzatuviga (change tracker) aralashmaydi.</summary>
public sealed class IdempotencyStore : IIdempotencyStore
{
    private readonly MedFlowDbContext _db;
    public IdempotencyStore(MedFlowDbContext db) => _db = db;

    public async Task<bool> TryBeginAsync(string keyHash, string requestHash, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var inserted = await _db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO \"ADM\".\"IDEMPOTENCY_KEYS\" (\"KEY_HASH\", \"REQUEST_HASH\", \"CREATED_AT\") VALUES ({keyHash}, {requestHash}, {now}) ON CONFLICT DO NOTHING", ct);
        return inserted == 1;
    }

    public Task<IdempotencyEntry?> GetAsync(string keyHash, CancellationToken ct = default)
        => _db.Set<IdempotencyRecord>().AsNoTracking()
            .Where(r => r.KeyHash == keyHash)
            .Select(r => new IdempotencyEntry(r.RequestHash, r.StatusCode, r.ResponseBody))
            .FirstOrDefaultAsync(ct);

    public Task CompleteAsync(string keyHash, int statusCode, string responseBody, CancellationToken ct = default)
        => _db.Set<IdempotencyRecord>().Where(r => r.KeyHash == keyHash)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.StatusCode, statusCode).SetProperty(r => r.ResponseBody, responseBody), ct);

    public Task ForgetAsync(string keyHash, CancellationToken ct = default)
        => _db.Set<IdempotencyRecord>().Where(r => r.KeyHash == keyHash && r.StatusCode == null).ExecuteDeleteAsync(ct);

    public Task<int> DeleteOlderThanAsync(DateTimeOffset olderThan, CancellationToken ct = default)
        => _db.Set<IdempotencyRecord>().Where(r => r.CreatedAt < olderThan).ExecuteDeleteAsync(ct);
}

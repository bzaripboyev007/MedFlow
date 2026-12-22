using System.Data;
using MedFlow.Application.Common.Interfaces;
using Npgsql;

namespace MedFlow.DataLayer.Repository;

/// <summary>pg_try_advisory_lock: alohida, uzoq yashaydigan ulanishda ushlanadi (pool'dan tashqarida).</summary>
public sealed class PostgresDistributedLock : IDistributedLock
{
    private readonly string _connectionString;

    public PostgresDistributedLock(string connectionString)
    {
        // Pooling=false: ulanish yopilganda qulf ham darhol bo'shaydi
        _connectionString = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString;
    }

    public async Task<IHeldLock?> TryAcquireAsync(string name, CancellationToken ct = default)
    {
        var connection = new NpgsqlConnection(_connectionString);
        try
        {
            await connection.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtextextended(@name, 0))", connection);
            cmd.Parameters.AddWithValue("name", name);
            if (await cmd.ExecuteScalarAsync(ct) is true)
            {
                return new HeldLock(connection);
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }

        await connection.DisposeAsync();
        return null;
    }

    private sealed class HeldLock : IHeldLock
    {
        private readonly NpgsqlConnection _connection;
        public HeldLock(NpgsqlConnection connection) => _connection = connection;

        public async Task<bool> IsHeldAsync(CancellationToken ct = default)
        {
            if (_connection.State != ConnectionState.Open) return false;
            try
            {
                await using var cmd = new NpgsqlCommand("SELECT 1", _connection);
                await cmd.ExecuteScalarAsync(ct);
                return true;
            }
            catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
            {
                return false;
            }
        }

        // Ulanish yopilishi qulfni bo'shatadi
        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }
}

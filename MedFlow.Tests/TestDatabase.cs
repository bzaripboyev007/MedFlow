using MedFlow.Application;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.DataLayer.Repository;
using MedFlow.DataLayer.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MedFlow.Tests;

/// <summary>
/// Haqiqiy PostgreSQL'da vaqtinchalik baza (medflow_test_xxxx): migratsiyalar qo'llanadi, testlar tugagach baza o'chiriladi.
/// (InMemory provider xmin va int[] ni qo'llamaydi, shuning uchun haqiqiy baza kerak.)
/// Ulanish: MEDFLOW_TEST_CONNECTION muhit o'zgaruvchisi, yo'q bo'lsa - MedFlow dev loyihasining user-secrets'idagi
/// ConnectionStrings:Default (faqat baza nomi almashtiriladi).
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    private string _adminConnection = null!;
    private string _dbName = null!;
    private bool _created;

    public ServiceProvider Provider { get; private set; } = null!;

    /// <summary>Soxta bot tokeni: Mini App initData testlarda shu bilan imzolanadi.</summary>
    public const string TelegramBotToken = "123456:TEST-ONLY-BOT-TOKEN";
    public FakeNotifications Notifications { get; } = new();

    public async Task InitializeAsync()
    {
        var baseConnection = Environment.GetEnvironmentVariable("MEDFLOW_TEST_CONNECTION")
            ?? new ConfigurationBuilder()
                .AddUserSecrets("7dbb0fa5-ca97-4526-bcac-99c3c3a12dea")
                .Build()["ConnectionStrings:Default"]
            ?? throw new InvalidOperationException(
                "Test bazasiga ulanish topilmadi: MEDFLOW_TEST_CONNECTION o'zgaruvchisini yoki MedFlow user-secrets'ni sozlang.");

        var admin = new NpgsqlConnectionStringBuilder(baseConnection) { Database = "postgres", Pooling = false };
        _adminConnection = admin.ConnectionString;
        _dbName = "medflow_test_" + Guid.NewGuid().ToString("N")[..10];
        try
        {
            await using var conn = new NpgsqlConnection(_adminConnection);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{_dbName}\"", conn);
            await cmd.ExecuteNonQueryAsync();
            _created = true;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            // Foydalanuvchida CREATEDB huquqi yo'q: oldindan ochilgan test bazasi ishlatiladi (bir marta,
            // superuser bilan: CREATE DATABASE medflow_test OWNER medflow;). Ichi har safar tozalanadi.
            _dbName = Environment.GetEnvironmentVariable("MEDFLOW_TEST_DATABASE") ?? "medflow_test";
            if (!_dbName.Contains("test", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Xavfsizlik: test bazasi nomida 'test' bo'lishi shart.");
            await WipeAsync(new NpgsqlConnectionStringBuilder(baseConnection) { Database = _dbName, Pooling = false }.ConnectionString);
        }

        var testConnection = new NpgsqlConnectionStringBuilder(baseConnection) { Database = _dbName }.ConnectionString;
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = testConnection,
                ["Jwt:SigningKey"] = "test-signing-key-only-for-unit-tests-0123456789",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddSingleton<ICurrentUser>(new FakeCurrentUser());
        services.AddSingleton<INotificationSender>(Notifications);
        services.AddSingleton(Options.Create(new PricingOptions { HomeVisitFee = 25000m }));
        services.AddSingleton(Options.Create(new TelegramOptions { BotToken = TelegramBotToken }));
        services.AddDataLayerRepository(config);
        services.AddApplication();
        services.AddSingleton<IPasswordHasher, FakePasswordHasher>();
        services.AddSingleton<IFileStorageService, FakeFileStorage>();
        services.AddSingleton<IJwtTokenService, MedFlow.Infrastructure.Auth.JwtTokenService>();
        services.AddSingleton<ITelegramOtpSender, FakeTelegram>();
        Provider = services.BuildServiceProvider();

        await using var scope = Provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MedFlowDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (Provider is not null) await Provider.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        if (!_created) return;
        await using var conn = new NpgsqlConnection(_adminConnection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_dbName}\" WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task WipeAsync(string connectionString)
    {
        try
        {
            await using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                DO $$ DECLARE r record; BEGIN
                  FOR r IN SELECT nspname FROM pg_namespace
                           WHERE nspname NOT LIKE 'pg\_%' AND nspname <> 'information_schema' AND nspname <> 'public'
                  LOOP EXECUTE format('DROP SCHEMA %I CASCADE', r.nspname); END LOOP;
                  DROP SCHEMA public CASCADE; CREATE SCHEMA public;
                END $$;
                """, conn);
            await cmd.ExecuteNonQueryAsync();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            throw new InvalidOperationException(
                "Test bazasi yo'q. Bir marta superuser (postgres) bilan yarating: CREATE DATABASE medflow_test OWNER medflow;", ex);
        }
    }

    public AsyncServiceScope NewScope() => Provider.CreateAsyncScope();
}

[CollectionDefinition("db")]
public class DbCollection : ICollectionFixture<TestDatabase> { }

public sealed class FakeFileStorage : IFileStorageService
{
    public Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default) => Task.FromResult("test/" + fileName);
    public Task<string> GetDownloadUrlAsync(string storageKey, CancellationToken ct = default) => Task.FromResult(storageKey);
    public Task<StoredFile?> OpenReadAsync(string storageKey, CancellationToken ct = default) => Task.FromResult<StoredFile?>(null);
    public Task DeleteAsync(string storageKey, CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class FakePasswordHasher : IPasswordHasher
{
    public string Hash(string password) => "hash:" + password;
    public bool Verify(string password, string passwordHash) => passwordHash == Hash(password);
}

public sealed class FakeTelegram : ITelegramOtpSender
{
    public Task<bool> SendMessageAsync(long chatId, string text, CancellationToken ct = default) => Task.FromResult(true);
    public Task<bool> SendMessageAsync(long chatId, string text, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
        => Task.FromResult(true);
}

public sealed class FakeCurrentUser : ICurrentUser
{
    public long? UserId => null;
}

/// <summary>Telegramga yubormaydi, faqat nima yuborilishi kerakligini yodda saqlaydi.</summary>
public sealed class FakeNotifications : INotificationSender
{
    public List<string> Messages { get; } = new();
    private void Add(string m) { lock (Messages) Messages.Add(m); }

    public Task<bool> NotifyPatientAsync(long patientId, string message, CancellationToken ct = default) { Add(message); return Task.FromResult(true); }
    /// <summary>Hamshiralarga ketgan xabarlar: kimga, matn, tugmalar ("Qabul qildim" bor-yo'qligini tekshirish uchun).</summary>
    public List<(int NurseId, string Message, IReadOnlyList<IReadOnlyList<NotificationButton>>? Buttons)> NurseMessages { get; } = new();
    public List<string> AdminMessages { get; } = new();
    /// <summary>false - adminlar botga ulanmagan (xabar yetib bormaydi).</summary>
    public bool AdminsLinked { get; set; } = true;

    public Task<bool> NotifyNurseAsync(int nurseId, string message, CancellationToken ct = default)
    {
        Add(message);
        lock (NurseMessages) NurseMessages.Add((nurseId, message, null));
        return Task.FromResult(true);
    }
    public Task<bool> NotifyNurseAsync(int nurseId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
    {
        Add(message);
        lock (NurseMessages) NurseMessages.Add((nurseId, message, buttons));
        return Task.FromResult(true);
    }
    public Task<bool> NotifyPhoneAsync(string? phone, string message, CancellationToken ct = default) { Add(message); return Task.FromResult(true); }
    /// <summary>Telefon raqamiga tugmalar bilan ketgan xabarlar (eslatmadagi tugmani tekshirish uchun).</summary>
    public List<(string? Phone, string Message, IReadOnlyList<IReadOnlyList<NotificationButton>> Buttons)> PhoneMessages { get; } = new();
    public Task<bool> NotifyPhoneAsync(string? phone, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default)
    {
        Add(message);
        lock (PhoneMessages) PhoneMessages.Add((phone, message, buttons));
        return Task.FromResult(true);
    }
    public Task<bool> NotifyPatientAsync(long patientId, string message, IReadOnlyList<IReadOnlyList<NotificationButton>> buttons, CancellationToken ct = default) { Add(message); return Task.FromResult(true); }
    /// <summary>Shu raqam adminning chatiga ulangan deb hisoblanadi.</summary>
    public string? AdminChatPhone { get; set; }
    public Task<bool> IsAdminChatAsync(string? phone, CancellationToken ct = default) =>
        Task.FromResult(AdminChatPhone is not null && phone == AdminChatPhone);
    public Task<bool> NotifyAdminsAsync(string message, CancellationToken ct = default)
    {
        Add(message);
        lock (AdminMessages) AdminMessages.Add(message);
        return Task.FromResult(AdminsLinked);
    }
}

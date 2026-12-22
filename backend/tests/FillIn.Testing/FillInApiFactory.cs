using FillIn.Shared.Contracts;
using FillIn.Shared.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Xunit;

namespace FillIn.Testing;

/// <summary>
/// Starts the real API against a throwaway PostgreSQL database (created by the migrations,
/// dropped at the end). Needs FILLIN_TEST_DB: a connection string for a user that can create
/// databases, e.g. "Host=localhost;Username=postgres;Password=...".
/// </summary>
public class FillInApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestSigningKey = "test-only-signing-key-with-at-least-32-bytes!";

    private readonly string _databaseName = $"fillin_test_{Guid.NewGuid():N}";

    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);
    public CapturingNotificationSender Notifications { get; } = new();

    private static string AdminConnectionString =>
        Environment.GetEnvironmentVariable("FILLIN_TEST_DB")
        ?? throw new InvalidOperationException(
            "Set the FILLIN_TEST_DB environment variable to a PostgreSQL connection string " +
            "with permission to create databases, e.g. Host=localhost;Username=postgres;Password=...");

    public string MediaPath { get; } = Path.Combine(Path.GetTempPath(), $"fillin-test-media-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = _databaseName }.ConnectionString;

        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:FillIn", connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Jwt:SigningKey", TestSigningKey);
        // The test client talks plain HTTP to the in-memory server (HTTPS enforcement has its own tests).
        builder.UseSetting("Https:Enforce", "false");
        // Every test client shares one IP; the per-IP limit is not what these tests check.
        builder.UseSetting("AuthThrottling:RequestsPerMinutePerIp", "100000");
        // Court photos go to a throw-away folder, deleted with the factory.
        builder.UseSetting("Storage:LocalPath", MediaPath);
        // The Data Protection key ring too (a real folder, like production, but disposable).
        builder.UseSetting("DataProtection:KeysPath", Path.Combine(MediaPath, "dp-keys"));
        // Emails are captured (see ConfigureTestServices); a provider that also passes the Production startup check.
        builder.UseSetting("Email:Provider", "Smtp");
        builder.UseSetting("Email:Smtp:Host", "smtp.invalid");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.RemoveAll<INotificationSender>();
            services.AddSingleton<INotificationSender>(Notifications);
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Notifications);
        });
    }

    public Task InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        if (Directory.Exists(MediaPath)) Directory.Delete(MediaPath, recursive: true);
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(AdminConnectionString);
        await connection.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
        await drop.ExecuteNonQueryAsync();
    }
}

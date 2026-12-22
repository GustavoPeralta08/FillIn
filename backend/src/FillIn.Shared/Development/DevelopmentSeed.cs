using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FillIn.Shared.Development;

/// <summary>
/// DEVELOPMENT ONLY. One module's part of the sample data loaded by <c>dotnet FillIn.Api.dll seed</c>. Each module seeds
/// its own tables through its own services and passes what the next step needs in <see cref="DevelopmentSeedContext"/>.
/// Steps must be idempotent: running the seed twice changes nothing.
/// </summary>
public interface IDevelopmentSeedStep
{
    /// <summary>Lower runs first (Identity 10, Clubs 20).</summary>
    int Order { get; }

    Task RunAsync(DevelopmentSeedContext context, CancellationToken ct);
}

/// <summary>What the steps share. Filled as they run.</summary>
public sealed class DevelopmentSeedContext
{
    /// <summary>Password of every sample account ("DevSeed:Password"). Dev data only.</summary>
    public required string Password { get; init; }

    public Guid ClubOwnerUserId { get; set; }
    public Guid PlayerUserId { get; set; }
    public Guid ClubId { get; set; }

    /// <summary>Human-readable lines printed at the end (accounts, ids).</summary>
    public List<string> Summary { get; } = [];
}

public static class DevelopmentSeeder
{
    public const string DefaultPassword = "Demo12345";

    /// <summary>Runs every module's step in order. The caller checks the environment is Development.</summary>
    public static async Task<DevelopmentSeedContext> RunAsync(IServiceProvider services, string? password, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("FillIn.DevSeed");
        var context = new DevelopmentSeedContext { Password = string.IsNullOrWhiteSpace(password) ? DefaultPassword : password };
        foreach (var step in scope.ServiceProvider.GetServices<IDevelopmentSeedStep>().OrderBy(s => s.Order))
        {
            logger.LogInformation("Seeding {Step}", step.GetType().Name);
            await step.RunAsync(context, ct);
        }

        return context;
    }
}

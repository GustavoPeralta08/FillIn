using FillIn.Shared.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Bookings.Application;

/// <summary>Every Bookings:HoldReleaseInterval, releases bookings that weren't paid in time.</summary>
internal sealed class ExpiredHoldsBackgroundService(
    IServiceScopeFactory scopes,
    IOptions<BookingOptions> options,
    TimeProvider clock,
    ILogger<ExpiredHoldsBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Each tick waits for the period; nothing runs back to back. Each run gets its own scope (and DbContext).
        using var timer = new PeriodicTimer(SweepInterval.Resolve(options.Value.HoldReleaseInterval, "Expired hold release", logger), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var releaser = scope.ServiceProvider.GetRequiredService<HoldReleaser>();
                var released = await releaser.ReleaseExpiredAsync(courtId: null, stoppingToken);
                if (released > 0)
                {
                    logger.LogInformation("Released {Count} unpaid held bookings", released);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // Keep running: the next tick retries, and booking creation also releases per court.
                logger.LogError(ex, "Could not release expired held bookings");
            }
        }
    }
}

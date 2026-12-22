using FillIn.Modules.Identity.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FillIn.Api;

/// <summary>
/// Readiness: the API can reach PostgreSQL. Only on /health/ready; /health (liveness) never touches the database,
/// so a short database outage doesn't make the orchestrator restart a healthy API.
/// </summary>
internal sealed class DatabaseHealthCheck(IdentityModuleDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("PostgreSQL is not reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("PostgreSQL is not reachable.", ex);
        }
    }
}

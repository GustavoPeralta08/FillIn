using Microsoft.Extensions.Logging;

namespace FillIn.Shared.Hosting;

/// <summary>
/// The period of a background sweep. A misconfigured value (zero, negative, a few milliseconds) would make the sweep
/// run back to back and hog the database connection pool, so it is raised to a safe minimum and logged at startup.
/// </summary>
public static class SweepInterval
{
    public static readonly TimeSpan Minimum = TimeSpan.FromSeconds(5);

    public static TimeSpan Resolve(TimeSpan configured, string sweep, ILogger logger)
    {
        if (configured < Minimum)
        {
            logger.LogWarning("{Sweep}: interval {Configured} is too short; using {Minimum}", sweep, configured, Minimum);
            return Minimum;
        }

        logger.LogInformation("{Sweep} runs every {Interval}", sweep, configured);
        return configured;
    }
}

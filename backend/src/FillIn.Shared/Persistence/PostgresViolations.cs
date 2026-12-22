using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FillIn.Shared.Persistence;

/// <summary>Recognizes database rule violations so they can become friendly 409/400 errors.</summary>
public static class PostgresViolations
{
    public static bool IsUniqueViolation(this DbUpdateException exception, string constraintName)
        => Is(exception, PostgresErrorCodes.UniqueViolation, constraintName);

    public static bool IsExclusionViolation(this DbUpdateException exception, string constraintName)
        => Is(exception, PostgresErrorCodes.ExclusionViolation, constraintName);

    /// <summary>
    /// Two transactions inserting overlapping rows into an exclusion constraint at the same instant can
    /// deadlock on each other's index entries: PostgreSQL aborts one with 40P01 instead of 23P01.
    /// Nothing was written, so the caller can retry and then gets the normal conflict.
    /// </summary>
    /// <remarks>
    /// EF's retrying execution strategy treats a deadlock as transient: it retries, and when it gives up it wraps the
    /// failure ("likely due to a transient failure"). So the whole exception chain is searched.
    /// </remarks>
    public static bool IsDeadlock(this Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected }) return true;
        }

        return false;
    }

    private static bool Is(DbUpdateException exception, string sqlState, string constraintName)
        => exception.InnerException is PostgresException pg
           && pg.SqlState == sqlState
           && pg.ConstraintName == constraintName;
}

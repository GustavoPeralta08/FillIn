using Microsoft.EntityFrameworkCore;

namespace FillIn.Shared.Persistence;

public static class ModuleDbContextOptions
{
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    /// <summary>
    /// Common Npgsql setup for a module's DbContext. Each module keeps its tables AND its
    /// migrations history inside its own PostgreSQL schema, so it can be moved to its own
    /// database later without touching the other modules.
    /// </summary>
    public static DbContextOptionsBuilder UseModuleDatabase(
        this DbContextOptionsBuilder options, string connectionString, string schema)
        => options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, schema))
            .UseSnakeCaseNamingConvention();
}

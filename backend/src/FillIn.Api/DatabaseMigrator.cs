using FillIn.Modules.Notifications.Persistence;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Modules.Identity.Persistence;
using FillIn.Modules.Payments.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Api;

internal static class DatabaseMigrator
{
    /// <summary>Applies pending migrations of every module, each in its own schema.</summary>
    public static async Task MigrateModuleDatabasesAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        DbContext[] contexts =
        [
            scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>(),
            scope.ServiceProvider.GetRequiredService<ClubsDbContext>(),
            scope.ServiceProvider.GetRequiredService<BookingsDbContext>(),
            scope.ServiceProvider.GetRequiredService<PaymentsDbContext>(),
            scope.ServiceProvider.GetRequiredService<NotificationsDbContext>(),
        ];

        foreach (var context in contexts)
        {
            await context.Database.MigrateAsync();
        }
    }
}

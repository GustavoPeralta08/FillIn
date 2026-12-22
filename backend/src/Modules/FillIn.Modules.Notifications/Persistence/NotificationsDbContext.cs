using FillIn.Modules.Notifications.Domain;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Notifications.Persistence;

public class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public const string Schema = "notifications";

    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationsDbContext).Assembly);
    }
}

internal static class NotificationsConstraints
{
    public const string UniqueDedupeKey = "ux_notifications_dedupe_key";
    public const string UniquePushAddress = "ux_push_subscriptions_address";
}

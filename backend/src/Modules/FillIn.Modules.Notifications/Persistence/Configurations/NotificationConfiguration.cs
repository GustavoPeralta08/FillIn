using FillIn.Modules.Notifications.Domain;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Notifications.Persistence.Configurations;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> notification)
    {
        notification.ToTable("notifications");
        notification.HasKey(n => n.Id);
        notification.Property(n => n.Kind).StoredAsText<NotificationKind>();
        notification.Property(n => n.Title).HasMaxLength(120);
        notification.Property(n => n.Body).HasMaxLength(500);
        notification.Property(n => n.Url).HasMaxLength(500);
        notification.Property(n => n.DedupeKey).HasMaxLength(200);
        notification.HasIndex(n => n.DedupeKey).IsUnique().HasDatabaseName(NotificationsConstraints.UniqueDedupeKey);
        // The center lists a user's latest notifications and counts the unread ones.
        notification.HasIndex(n => new { n.UserId, n.CreatedAt });
    }
}

internal sealed class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscription>
{
    public void Configure(EntityTypeBuilder<PushSubscription> subscription)
    {
        subscription.ToTable("push_subscriptions");
        subscription.HasKey(s => s.Id);
        subscription.Property(s => s.Platform).StoredAsText<PushPlatform>();
        subscription.Property(s => s.Address).HasMaxLength(2048);
        subscription.Property(s => s.P256dh).HasMaxLength(128);
        subscription.Property(s => s.Auth).HasMaxLength(64);
        subscription.HasIndex(s => s.Address).IsUnique().HasDatabaseName(NotificationsConstraints.UniquePushAddress);
        subscription.HasIndex(s => s.UserId);
    }
}

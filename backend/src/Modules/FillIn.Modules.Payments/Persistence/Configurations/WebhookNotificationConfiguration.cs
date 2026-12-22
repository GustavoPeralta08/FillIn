using FillIn.Modules.Payments.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Payments.Persistence.Configurations;

internal sealed class WebhookNotificationConfiguration : IEntityTypeConfiguration<WebhookNotification>
{
    public void Configure(EntityTypeBuilder<WebhookNotification> notification)
    {
        notification.ToTable("webhook_notifications");
        notification.HasKey(n => n.Id).HasName(PaymentsConstraints.WebhookNotificationsPrimaryKey);
        notification.Property(n => n.Id).HasMaxLength(128);
        notification.Property(n => n.Topic).HasMaxLength(64);
        notification.Property(n => n.ResourceId).HasMaxLength(64);
    }
}

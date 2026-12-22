using FillIn.Modules.Notifications.Persistence;
using FillIn.Modules.Notifications.Push;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Notifications.Application;

/// <summary>Sends queued notifications to every device of their user; forgets devices that are gone.</summary>
internal sealed class PushDispatcher(PushQueue queue, IServiceScopeFactory scopes, ILogger<PushDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var notificationId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await SendAsync(scope.ServiceProvider, notificationId, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Push for notification {NotificationId} failed", notificationId);
            }
        }
    }

    internal static async Task SendAsync(IServiceProvider services, Guid notificationId, CancellationToken ct)
    {
        var db = services.GetRequiredService<NotificationsDbContext>();
        var senders = services.GetServices<IPushSender>().ToList();
        var clock = services.GetRequiredService<TimeProvider>();

        var notification = await db.Notifications.AsNoTracking().SingleOrDefaultAsync(n => n.Id == notificationId, ct);
        if (notification is null) return;

        var message = new PushMessage(notification.Id, PushKinds.Slug(notification.Kind), notification.Title, notification.Body, notification.Url);
        var devices = await db.PushSubscriptions.Where(s => s.UserId == notification.UserId).ToListAsync(ct);
        foreach (var device in devices)
        {
            var sender = senders.FirstOrDefault(s => s.Handles(device.Platform));
            var result = sender is null ? PushResult.Skipped : await sender.SendAsync(device, message, ct);
            if (result == PushResult.Gone) db.PushSubscriptions.Remove(device);
            else if (result == PushResult.Sent) device.LastSentAt = clock.GetUtcNow().UtcDateTime;
        }

        await db.SaveChangesAsync(ct);
    }
}

internal static class PushKinds
{
    public static string Slug(FillIn.Shared.Contracts.NotificationKind kind) => kind switch
    {
        FillIn.Shared.Contracts.NotificationKind.BookingConfirmed => "booking_confirmed",
        FillIn.Shared.Contracts.NotificationKind.PaymentPending => "payment_pending",
        FillIn.Shared.Contracts.NotificationKind.MatchComplete => "match_complete",
        FillIn.Shared.Contracts.NotificationKind.BookingCancelled => "booking_cancelled",
        FillIn.Shared.Contracts.NotificationKind.PaymentRefunded => "payment_refunded",
        FillIn.Shared.Contracts.NotificationKind.SlotReleased => "slot_released",
        _ => "reminder",
    };
}

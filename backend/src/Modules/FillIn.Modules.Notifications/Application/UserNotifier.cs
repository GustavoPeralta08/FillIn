using System.Threading.Channels;
using FillIn.Modules.Notifications.Domain;
using FillIn.Modules.Notifications.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FillIn.Modules.Notifications.Application;

/// <summary>
/// Saves each notification once (by its dedupe key) and queues its push. The push goes out in
/// the background so a slow push service never slows down a booking or a payment.
/// </summary>
internal sealed class UserNotifier(
    NotificationsDbContext db,
    PushQueue queue,
    TimeProvider clock,
    ILogger<UserNotifier> logger) : IUserNotifier
{
    public async Task NotifyAsync(IReadOnlyCollection<UserNotification> notifications, CancellationToken ct = default)
    {
        foreach (var item in notifications)
        {
            try
            {
                if (await db.Notifications.AnyAsync(n => n.DedupeKey == item.DedupeKey, ct)) continue;

                var notification = new Notification
                {
                    UserId = item.UserId,
                    Kind = item.Kind,
                    Title = item.Title,
                    Body = item.Body,
                    Url = item.Url,
                    DedupeKey = item.DedupeKey,
                    CreatedAt = clock.GetUtcNow().UtcDateTime,
                };
                db.Notifications.Add(notification);
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException ex) when (ex.IsUniqueViolation(NotificationsConstraints.UniqueDedupeKey))
                {
                    db.Entry(notification).State = EntityState.Detached; // someone else notified it first
                    continue;
                }

                queue.Enqueue(notification.Id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not save notification {DedupeKey}", item.DedupeKey);
            }
        }
    }
}

/// <summary>Notifications waiting for their push. In memory: after a restart they stay in the center only.</summary>
internal sealed class PushQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(10_000)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
    });

    public void Enqueue(Guid notificationId) => _channel.Writer.TryWrite(notificationId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

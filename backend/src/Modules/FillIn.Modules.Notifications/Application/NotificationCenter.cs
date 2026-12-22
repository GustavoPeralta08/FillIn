using FillIn.Modules.Notifications.Contracts;
using FillIn.Modules.Notifications.Domain;
using FillIn.Modules.Notifications.Persistence;
using FillIn.Modules.Notifications.Push;
using FillIn.Shared.Persistence;
using FillIn.Shared.Results;
using FillIn.Shared.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Notifications.Application;

internal static class NotificationErrors
{
    public static readonly Error NotFound = Error.NotFound("notification_not_found", "No encontramos la notificación.");

    public static readonly Error InvalidSubscription =
        Error.Validation("invalid_push_subscription", "No pudimos activar las notificaciones en este dispositivo.");
}

/// <summary>The player's notification center and the devices that get their push notifications.</summary>
internal sealed class NotificationCenter(NotificationsDbContext db, IOptions<WebPushOptions> webPush, TimeProvider clock)
{
    public const int PageSize = 50;

    public async Task<NotificationListResponse> ListAsync(Guid userId, CancellationToken ct)
    {
        var items = await db.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Take(PageSize)
            .ToListAsync(ct);
        return new NotificationListResponse(
            items.Select(n => new NotificationItem(n.Id, n.Kind, n.Title, n.Body, n.Url,
                CordobaTime.ToLocal(n.CreatedAt), n.ReadAt is not null)).ToList(),
            await UnreadAsync(userId, ct));
    }

    public Task<int> UnreadAsync(Guid userId, CancellationToken ct)
        => db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, ct);

    public async Task<Result<UnreadCountResponse>> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken ct)
    {
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct);
        if (notification is null) return NotificationErrors.NotFound;
        notification.ReadAt ??= clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return new UnreadCountResponse(await UnreadAsync(userId, ct));
    }

    public async Task<UnreadCountResponse> MarkAllReadAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await db.Notifications
            .Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(n => n.ReadAt, now), ct);
        return new UnreadCountResponse(0);
    }

    public PushConfigResponse PushConfig()
        => new(webPush.Value.IsConfigured ? webPush.Value.PublicKey : null);

    /// <summary>Saves this device for the user (a device moves to whoever signs in on it last).</summary>
    public async Task<Result> SubscribeAsync(Guid userId, PushSubscriptionRequest request, CancellationToken ct)
    {
        var platform = request.Platform ?? PushPlatform.Web;
        string? address;
        if (platform == PushPlatform.Web)
        {
            address = request.Endpoint?.Trim();
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || string.IsNullOrWhiteSpace(request.Keys?.P256dh) || string.IsNullOrWhiteSpace(request.Keys?.Auth)
                || address!.Length > 2048)
            {
                return NotificationErrors.InvalidSubscription;
            }
        }
        else
        {
            address = request.Token?.Trim();
            if (string.IsNullOrEmpty(address) || address.Length > 2048) return NotificationErrors.InvalidSubscription;
        }

        var existing = await db.PushSubscriptions.SingleOrDefaultAsync(s => s.Address == address, ct);
        if (existing is null)
        {
            existing = new PushSubscription { Address = address, CreatedAt = clock.GetUtcNow().UtcDateTime };
            db.PushSubscriptions.Add(existing);
        }

        existing.UserId = userId;
        existing.Platform = platform;
        existing.P256dh = platform == PushPlatform.Web ? request.Keys!.P256dh : null;
        existing.Auth = platform == PushPlatform.Web ? request.Keys!.Auth : null;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(NotificationsConstraints.UniquePushAddress))
        {
            // The same device registered twice at once: the other request saved it.
        }

        return Result.Success();
    }

    public async Task UnsubscribeAsync(Guid userId, RemovePushSubscriptionRequest request, CancellationToken ct)
    {
        var address = (request.Endpoint ?? request.Token)?.Trim();
        if (string.IsNullOrEmpty(address)) return;
        await db.PushSubscriptions.Where(s => s.Address == address && s.UserId == userId).ExecuteDeleteAsync(ct);
    }
}

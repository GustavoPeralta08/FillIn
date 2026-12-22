using FillIn.Modules.Notifications.Domain;
using FillIn.Shared.Contracts;

namespace FillIn.Modules.Notifications.Contracts;

public sealed record NotificationItem(
    Guid Id,
    NotificationKind Kind,
    string Title,
    string Body,
    string Url,
    DateTimeOffset CreatedAt,
    bool Read);

public sealed record NotificationListResponse(IReadOnlyList<NotificationItem> Items, int UnreadCount);

public sealed record UnreadCountResponse(int Count);

/// <summary>Null when the server has no VAPID keys: Web Push is off.</summary>
public sealed record PushConfigResponse(string? WebPushPublicKey);

public sealed record PushKeys(string? P256dh, string? Auth);

/// <summary>
/// Web: <paramref name="Endpoint"/> and <paramref name="Keys"/> from PushSubscription.toJSON().
/// Native (Capacitor): <paramref name="Token"/> from the push plugin's registration.
/// </summary>
public sealed record PushSubscriptionRequest(PushPlatform? Platform, string? Endpoint, PushKeys? Keys, string? Token);

/// <summary>Endpoint (web) or token (native) of the device to stop sending to.</summary>
public sealed record RemovePushSubscriptionRequest(string? Endpoint, string? Token);

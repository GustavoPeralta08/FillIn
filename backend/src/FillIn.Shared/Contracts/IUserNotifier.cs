namespace FillIn.Shared.Contracts;

/// <summary>
/// Implemented by the Notifications module: saves a notification in the player's notification
/// center and sends it as a push to their devices. Never throws: a failed push must not undo
/// the booking or payment that caused it.
/// </summary>
public interface IUserNotifier
{
    Task NotifyAsync(IReadOnlyCollection<UserNotification> notifications, CancellationToken cancellationToken = default);
}

public enum NotificationKind
{
    BookingConfirmed,
    PaymentPending,
    MatchComplete,
    Reminder,
    BookingCancelled,
    PaymentRefunded,
    SlotReleased,
}

/// <param name="Url">In-app path to open, e.g. "/pago?bookingId=…".</param>
/// <param name="DedupeKey">The same key is only notified once (e.g. "reminder:{bookingId}:{userId}").</param>
public sealed record UserNotification(Guid UserId, NotificationKind Kind, string Title, string Body, string Url, string DedupeKey);

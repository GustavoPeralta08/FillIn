using FillIn.Shared.Contracts;

namespace FillIn.Modules.Notifications.Domain;

/// <summary>One entry of a player's notification center.</summary>
public class Notification
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>User from the Identity module. No foreign key.</summary>
    public Guid UserId { get; set; }

    public NotificationKind Kind { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";

    /// <summary>In-app path to open.</summary>
    public string Url { get; set; } = "";

    /// <summary>Unique: the same event is never notified twice.</summary>
    public string DedupeKey { get; set; } = "";

    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
}

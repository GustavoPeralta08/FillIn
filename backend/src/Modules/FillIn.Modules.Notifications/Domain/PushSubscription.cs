namespace FillIn.Modules.Notifications.Domain;

public enum PushPlatform { Web, Android, Ios }

/// <summary>A device that receives push notifications for a user.</summary>
public class PushSubscription
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public PushPlatform Platform { get; set; }

    /// <summary>Web: the push service endpoint URL. Native: the FCM/APNs device token. Unique.</summary>
    public string Address { get; set; } = "";

    /// <summary>Web only: the browser's P-256 public key (base64url).</summary>
    public string? P256dh { get; set; }

    /// <summary>Web only: the browser's auth secret (base64url).</summary>
    public string? Auth { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? LastSentAt { get; set; }
}

namespace FillIn.Modules.Identity.Domain;

public enum OtpChannel { Email, Phone }

/// <summary>
/// One-time code to verify an email or phone. Only a hash is stored. Only the newest code
/// for a user and channel is valid; it expires, allows a few attempts and works once.
/// </summary>
public class OtpCode
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public OtpChannel Channel { get; set; }
    public required string CodeHash { get; set; }
    public short Attempts { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? ConsumedAt { get; set; }
}

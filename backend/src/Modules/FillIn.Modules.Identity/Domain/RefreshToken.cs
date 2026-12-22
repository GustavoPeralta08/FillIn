namespace FillIn.Modules.Identity.Domain;

/// <summary>
/// Long-lived token used to get new access tokens. Only its SHA-256 hash is stored.
/// Tokens rotate: each use revokes it and points <see cref="ReplacedByTokenId"/> to the new one.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public required string TokenHash { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }

    /// <summary>PostgreSQL xmin: two parallel refreshes with the same token can't both succeed.</summary>
    public uint Version { get; set; }
}

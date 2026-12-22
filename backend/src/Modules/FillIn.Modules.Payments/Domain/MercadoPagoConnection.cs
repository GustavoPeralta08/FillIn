namespace FillIn.Modules.Payments.Domain;

/// <summary>
/// A club's Mercado Pago seller account, connected through OAuth. FillIn creates checkouts with
/// the seller's token so the money goes to the club, minus FillIn's marketplace fee.
/// Tokens are encrypted with ASP.NET Core Data Protection; never stored or logged in clear text.
/// </summary>
public class MercadoPagoConnection
{
    /// <summary>One connection per club (Clubs module id, no FK).</summary>
    public Guid ClubId { get; set; }

    /// <summary>The seller's Mercado Pago user id; webhooks identify the seller with it.</summary>
    public long MpUserId { get; set; }

    public required string EncryptedAccessToken { get; set; }
    public required string EncryptedRefreshToken { get; set; }
    public string? PublicKey { get; set; }
    public DateTime ExpiresAt { get; set; }
    public bool LiveMode { get; set; }
    /// <summary>When the tokens were last renewed automatically. Null until the first renewal.</summary>
    public DateTime? RenewedAt { get; set; }

    /// <summary>Consecutive failed renewals; reset by a success or by the club reconnecting.</summary>
    public int RenewalFailures { get; set; }

    /// <summary>Earliest time for the next attempt after a failure (backoff). Null when nothing is pending.</summary>
    public DateTime? NextRenewalAttemptAt { get; set; }

    public Guid ConnectedByUserId { get; set; }
    public DateTime ConnectedAt { get; set; }
}

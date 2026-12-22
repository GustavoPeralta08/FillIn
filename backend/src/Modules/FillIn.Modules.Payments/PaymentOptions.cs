namespace FillIn.Modules.Payments;

public sealed class PaymentOptions
{
    public const string Section = "Payments";

    /// <summary>
    /// Where the money goes: "SingleCollector" (default: every payment to the one test account in MercadoPago:AccessToken,
    /// no OAuth needed) or "ClubOAuth" (each club's own connected account, minus FillIn's fee). See IPaymentRouting.
    /// </summary>
    public string Routing { get; set; } = "SingleCollector";

    /// <summary>FillIn's commission, as a percentage of each payment, charged through marketplace_fee.</summary>
    public decimal PlatformFeePercent { get; set; } = 5m;

    /// <summary>Automatic renewal of the clubs' Mercado Pago OAuth tokens (they last about 180 days).</summary>
    public TokenRenewalOptions TokenRenewal { get; set; } = new();
}

public sealed class TokenRenewalOptions
{
    /// <summary>How often the background job looks for tokens about to expire.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>A token is renewed once it has less than this left, so a few failed attempts still leave time.</summary>
    public TimeSpan RenewBefore { get; set; } = TimeSpan.FromDays(30);

    /// <summary>Connections renewed per run.</summary>
    public int BatchSize { get; set; } = 50;
}

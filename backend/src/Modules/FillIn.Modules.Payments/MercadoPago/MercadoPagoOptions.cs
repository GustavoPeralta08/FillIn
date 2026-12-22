namespace FillIn.Modules.Payments.MercadoPago;

/// <summary>
/// Mercado Pago marketplace application settings. ClientSecret and WebhookSecret are secrets:
/// user-secrets in development, environment variables / a vault in production.
/// Use the application's TEST credentials and test users while UseSandbox is true.
/// </summary>
public sealed class MercadoPagoOptions
{
    public const string Section = "Payments:MercadoPago";

    public string ApiBaseUrl { get; set; } = "https://api.mercadopago.com";
    public string AuthorizationUrl { get; set; } = "https://auth.mercadopago.com/authorization";

    /// <summary>The marketplace application's id (APP_ID / client_id).</summary>
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>"Secret signature" of the application's webhooks, used to verify x-signature.</summary>
    public string WebhookSecret { get; set; } = string.Empty;

    /// <summary>Our OAuth callback, exactly as registered in the Mercado Pago application.</summary>
    public string RedirectUri { get; set; } = string.Empty;

    /// <summary>
    /// Public HTTPS base of the API as Mercado Pago reaches it: an ngrok tunnel locally, the real domain on the VPS.
    /// Set it with the environment variable Payments__MercadoPago__PublicApiBaseUrl (docker compose: FILLIN_PUBLIC_API_URL).
    /// The webhook URL is built from it. Empty: no notification_url is sent (only webhooks set up in the MP app arrive).
    /// </summary>
    public string PublicApiBaseUrl { get; set; } = string.Empty;

    /// <summary>Where the player app is served (Payments__MercadoPago__PlayerAppBaseUrl). The result screen is its /pago.</summary>
    public string PlayerAppBaseUrl { get; set; } = string.Empty;

    /// <summary>Full webhook URL. Optional override; normally derived from <see cref="PublicApiBaseUrl"/>.</summary>
    public string NotificationUrl { get; set; } = string.Empty;

    /// <summary>True: send players to sandbox_init_point (test payments, no real money).</summary>
    public bool UseSandbox { get; set; } = true;

    /// <summary>Club panel page to return to after connecting Mercado Pago.</summary>
    public string PanelReturnUrl { get; set; } = string.Empty;

    /// <summary>App page to return to after paying. Optional override; normally PlayerAppBaseUrl + "/pago".</summary>
    public string PlayerReturnUrl { get; set; } = string.Empty;

    /// <summary>The notification_url sent with each preference, or null when there is no public API URL.</summary>
    public string? ResolveNotificationUrl(string webhookRoute)
        => !string.IsNullOrWhiteSpace(NotificationUrl) ? NotificationUrl
            : !string.IsNullOrWhiteSpace(PublicApiBaseUrl) ? PublicApiBaseUrl.TrimEnd('/') + webhookRoute
            : null;

    /// <summary>The result screen every back_url points to.</summary>
    public string ResolvePlayerReturnUrl()
        => !string.IsNullOrWhiteSpace(PlayerReturnUrl) ? PlayerReturnUrl : PlayerAppBaseUrl.TrimEnd('/') + "/pago";
}

namespace FillIn.Modules.Notifications.Push;

/// <summary>
/// VAPID keys for Web Push (section "Notifications:WebPush"). Keep the private key in user-secrets
/// or the server's secret store. Without keys, Web Push is off: notifications still reach the
/// in-app center. Generate a pair once (P-256): see README / the step notes.
/// </summary>
public sealed class WebPushOptions
{
    public const string Section = "Notifications:WebPush";

    /// <summary>Contact the push services can reach, e.g. "mailto:soporte@fillin.app".</summary>
    public string Subject { get; set; } = "";

    /// <summary>Uncompressed P-256 public key (65 bytes), base64url. Browsers subscribe with it.</summary>
    public string PublicKey { get; set; } = "";

    /// <summary>P-256 private scalar (32 bytes), base64url. Secret.</summary>
    public string PrivateKey { get; set; } = "";

    public bool IsConfigured => PublicKey.Length > 0 && PrivateKey.Length > 0 && Subject.Length > 0;
}

namespace FillIn.Modules.Notifications.Email;

public enum EmailProvider
{
    /// <summary>Development: writes the whole email to the application log. Refused in Production.</summary>
    Log,

    /// <summary>Any SMTP server (STARTTLS on 587).</summary>
    Smtp,

    /// <summary>Resend's HTTP API (https://resend.com).</summary>
    Resend,
}

/// <summary>"Email" section. Credentials come from user-secrets or environment variables, never appsettings.</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    public EmailProvider Provider { get; set; } = EmailProvider.Log;

    /// <summary>Sender address, on a domain verified with the provider.</summary>
    public string FromAddress { get; set; } = "no-reply@fillin.local";

    public string FromName { get; set; } = "FillIn";

    public SmtpSettings Smtp { get; set; } = new();

    public ResendSettings Resend { get; set; } = new();

    /// <summary>Log provider only: if set, each email is also saved there as an .html file to preview it.</summary>
    public string? LogOutboxPath { get; set; }

    public sealed class SmtpSettings
    {
        public string? Host { get; set; }
        public int Port { get; set; } = 587;
        public string? Username { get; set; }
        public string? Password { get; set; }

        /// <summary>STARTTLS. Keep it on outside a local test server (System.Net.Mail has no implicit TLS on 465).</summary>
        public bool EnableSsl { get; set; } = true;
    }

    public sealed class ResendSettings
    {
        public string? ApiKey { get; set; }
        public string BaseUrl { get; set; } = "https://api.resend.com";
    }
}

namespace FillIn.Modules.Notifications.Sms;

public enum SmsProvider
{
    /// <summary>No SMS (default): phone numbers are optional and unverified; sign-up and verification go by email.</summary>
    None,

    /// <summary>Development only: writes each SMS (codes included) to the log. Refused in Production.</summary>
    Log,

    // To add a real provider (e.g. Twilio): add its value here, its settings below, an INotificationSender
    // implementation in this folder (an HttpClient call to the provider's REST API) and a case in AddSms().
}

/// <summary>"Sms" section. Provider credentials come from user-secrets or environment variables, never appsettings.</summary>
public sealed class SmsOptions
{
    public const string Section = "Sms";

    public SmsProvider Provider { get; set; } = SmsProvider.None;
}

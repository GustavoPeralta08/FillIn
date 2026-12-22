using FillIn.Shared.Contracts;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Identity.Options;

/// <summary>
/// "Verification": what a new account must verify. Email is always verified by code. The phone is optional and only
/// verified when an SMS provider is configured (Sms:Provider); RequirePhone makes that step mandatory.
/// </summary>
public sealed class VerificationOptions
{
    public const string Section = "Verification";

    /// <summary>Force the SMS step after sign-up. Needs a real SMS provider; false (default) = email alone is enough.</summary>
    public bool RequirePhone { get; set; }
}

/// <summary>Checked at startup: requiring phone verification without a way to send SMS would block every sign-up.</summary>
internal sealed class VerificationOptionsValidator(INotificationSender sms) : IValidateOptions<VerificationOptions>
{
    public ValidateOptionsResult Validate(string? name, VerificationOptions options)
        => options.RequirePhone && !sms.IsAvailable
            ? ValidateOptionsResult.Fail("Verification:RequirePhone=true needs an SMS provider (Sms:Provider). Set one or turn RequirePhone off.")
            : ValidateOptionsResult.Success;
}

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Notifications.Email;

/// <summary>Checked at startup: a misconfigured provider stops the API instead of silently losing emails.</summary>
internal sealed class EmailOptionsValidator(IHostEnvironment environment) : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.FromAddress) || !options.FromAddress.Contains('@'))
        {
            failures.Add("Email:FromAddress must be an email address.");
        }

        switch (options.Provider)
        {
            case EmailProvider.Log when environment.IsProduction():
                failures.Add("Email:Provider=Log writes codes to the log and is not allowed in Production. Use Smtp or Resend.");
                break;
            case EmailProvider.Smtp when string.IsNullOrWhiteSpace(options.Smtp.Host):
                failures.Add("Email:Smtp:Host is required with Email:Provider=Smtp.");
                break;
            case EmailProvider.Resend when string.IsNullOrWhiteSpace(options.Resend.ApiKey):
                failures.Add("Email:Resend:ApiKey is required with Email:Provider=Resend.");
                break;
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

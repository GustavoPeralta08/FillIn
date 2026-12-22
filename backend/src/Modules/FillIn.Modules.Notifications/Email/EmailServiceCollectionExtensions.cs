using FillIn.Shared.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Notifications.Email;

internal static class EmailServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IEmailSender"/> for the provider in Email:Provider, validated at startup.</summary>
    public static IServiceCollection AddEmail(this IServiceCollection services)
    {
        services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.Section).ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();

        services.AddSingleton<LogEmailSender>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddHttpClient<ResendEmailSender>(http => http.Timeout = TimeSpan.FromSeconds(15));

        services.AddScoped<IEmailSender>(provider =>
            provider.GetRequiredService<IOptions<EmailOptions>>().Value.Provider switch
            {
                EmailProvider.Smtp => provider.GetRequiredService<SmtpEmailSender>(),
                EmailProvider.Resend => provider.GetRequiredService<ResendEmailSender>(),
                _ => provider.GetRequiredService<LogEmailSender>(),
            });
        return services;
    }
}

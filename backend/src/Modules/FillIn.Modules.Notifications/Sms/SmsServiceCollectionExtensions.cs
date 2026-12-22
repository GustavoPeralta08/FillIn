using FillIn.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Notifications.Sms;

internal static class SmsServiceCollectionExtensions
{
    /// <summary>Registers <see cref="INotificationSender"/> for the provider in Sms:Provider, validated at startup.</summary>
    public static IServiceCollection AddSms(this IServiceCollection services)
    {
        services.AddOptions<SmsOptions>().BindConfiguration(SmsOptions.Section).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SmsOptions>, SmsOptionsValidator>();

        services.AddSingleton<DisabledSmsSender>();
        services.AddSingleton<LogSmsSender>();
        services.AddSingleton<INotificationSender>(provider =>
            provider.GetRequiredService<IOptions<SmsOptions>>().Value.Provider switch
            {
                SmsProvider.Log => provider.GetRequiredService<LogSmsSender>(),
                _ => provider.GetRequiredService<DisabledSmsSender>(),
            });
        return services;
    }
}

/// <summary>The log stub prints verification codes in clear text: never in Production.</summary>
internal sealed class SmsOptionsValidator(IHostEnvironment environment) : IValidateOptions<SmsOptions>
{
    public ValidateOptionsResult Validate(string? name, SmsOptions options)
        => options.Provider == SmsProvider.Log && environment.IsProduction()
            ? ValidateOptionsResult.Fail("Sms:Provider=Log writes codes to the log and is not allowed in Production. Use None or a real provider.")
            : ValidateOptionsResult.Success;
}

using FillIn.Shared.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FillIn.Testing;

/// <summary>Sms:Provider=None, as in production until an SMS provider is set up. Counts what would have been sent.</summary>
public sealed class NoSmsSender : INotificationSender
{
    public int Attempts { get; private set; }

    public bool IsAvailable => false;

    public Task SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
    {
        Attempts++;
        throw new InvalidOperationException("No SMS provider configured.");
    }
}

public static class NoSmsExtensions
{
    /// <summary>The same API with no SMS provider (emails are still captured by the factory).</summary>
    public static WebApplicationFactory<Program> WithoutSms(this FillInApiFactory factory, NoSmsSender sms)
        => factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<INotificationSender>();
            services.AddSingleton<INotificationSender>(sms);
        }));
}

using FillIn.Modules.Notifications.Application;
using FillIn.Modules.Notifications.Email;
using FillIn.Modules.Notifications.Endpoints;
using FillIn.Modules.Notifications.Persistence;
using FillIn.Modules.Notifications.Push;
using FillIn.Modules.Notifications.Sms;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Notifications;

public static class NotificationsModule
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<NotificationsDbContext>(options =>
            options.UseModuleDatabase(connectionString, NotificationsDbContext.Schema));
        services.AddOptions<WebPushOptions>().BindConfiguration(WebPushOptions.Section);

        // SMS (Sms:Provider: None by default, Log in development) and email (log in development, SMTP or Resend).
        services.AddSms();
        services.AddEmail();

        // Notification center + push.
        services.AddScoped<IUserNotifier, UserNotifier>();
        services.AddScoped<NotificationCenter>();
        services.AddSingleton<PushQueue>();
        services.AddHttpClient<WebPushSender>(http => http.Timeout = TimeSpan.FromSeconds(10));
        services.AddScoped<IPushSender>(provider => provider.GetRequiredService<WebPushSender>());
        services.AddScoped<IPushSender, NativePushSender>();
        services.AddHostedService<PushDispatcher>();
        return services;
    }

    public static IEndpointRouteBuilder MapNotificationsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapNotificationEndpoints();
        return app;
    }
}

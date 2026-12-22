using FillIn.Shared.Contracts;
using Microsoft.Extensions.Logging;

namespace FillIn.Modules.Notifications.Sms;

/// <summary>Sms:Provider=Log (Development only): writes each SMS, codes included, to the log instead of sending it.</summary>
internal sealed class LogSmsSender(ILogger<LogSmsSender> logger) : INotificationSender
{
    public bool IsAvailable => true;

    public Task SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
    {
        logger.LogWarning("[DEV SMS] To {PhoneNumber}: {Message}", phoneNumber, message);
        return Task.CompletedTask;
    }
}

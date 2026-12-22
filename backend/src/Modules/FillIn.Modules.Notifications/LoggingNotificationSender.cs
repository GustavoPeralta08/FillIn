using FillIn.Shared.Contracts;
using Microsoft.Extensions.Logging;

namespace FillIn.Modules.Notifications;

/// <summary>
/// STUB: writes SMS messages to the log instead of sending them.
/// TODO: replace with a real SMS provider before going to production — this stub logs OTP codes in clear text.
/// </summary>
internal sealed class LoggingNotificationSender(ILogger<LoggingNotificationSender> logger) : INotificationSender
{
    public Task SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
    {
        logger.LogWarning("[STUB SMS] To {PhoneNumber}: {Message}", phoneNumber, message);
        return Task.CompletedTask;
    }
}

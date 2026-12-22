using FillIn.Shared.Contracts;

namespace FillIn.Modules.Notifications.Sms;

/// <summary>Sms:Provider=None. Callers check <see cref="IsAvailable"/> first; sending anyway is a bug.</summary>
internal sealed class DisabledSmsSender : INotificationSender
{
    public bool IsAvailable => false;

    public Task SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
        => throw new InvalidOperationException("No SMS provider is configured (Sms:Provider=None). Check IsAvailable before sending.");
}

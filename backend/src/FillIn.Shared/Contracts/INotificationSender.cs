namespace FillIn.Shared.Contracts;

/// <summary>
/// Sends text messages (SMS) to users. Implemented by the Notifications module (provider chosen by Sms:Provider);
/// other modules depend only on this contract, never on the Notifications project itself. Email goes through
/// <see cref="FillIn.Shared.Email.IEmailSender"/>.
/// </summary>
public interface INotificationSender
{
    /// <summary>
    /// False when no SMS provider is configured (Sms:Provider=None): callers must not offer phone verification or
    /// SMS links, and <see cref="SendSmsAsync"/> would fail.
    /// </summary>
    bool IsAvailable { get; }

    Task SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default);
}

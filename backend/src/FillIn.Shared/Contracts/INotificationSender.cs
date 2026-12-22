namespace FillIn.Shared.Contracts;

/// <summary>
/// Sends text messages (SMS) to users. Implemented by the Notifications module; other modules depend
/// only on this contract, never on the Notifications project itself. Email goes through
/// <see cref="FillIn.Shared.Email.IEmailSender"/>.
/// </summary>
public interface INotificationSender
{
    Task SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default);
}

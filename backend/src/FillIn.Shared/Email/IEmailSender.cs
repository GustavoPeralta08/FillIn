namespace FillIn.Shared.Email;

/// <summary>One email: the HTML version and a plain-text version of the same content.</summary>
public sealed record EmailMessage(string To, string Subject, string HtmlBody, string TextBody);

/// <summary>
/// Sends email. Implemented by the Notifications module (log in development, SMTP or Resend in production);
/// other modules depend only on this contract.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

using FillIn.Shared.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Notifications.Email;

/// <summary>
/// Development sender: no SMTP needed. Writes the whole email (text version, with codes and links) to the log,
/// and the HTML to Email:LogOutboxPath when it is set. Refused in Production by <see cref="EmailOptionsValidator"/>.
/// </summary>
internal sealed class LogEmailSender(IOptions<EmailOptions> options, ILogger<LogEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        string? savedTo = null;
        if (options.Value.LogOutboxPath is { Length: > 0 } outbox)
        {
            Directory.CreateDirectory(outbox);
            var safeTo = string.Concat(message.To.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
            savedTo = Path.GetFullPath(Path.Combine(outbox, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{safeTo}.html"));
            await File.WriteAllTextAsync(savedTo, message.HtmlBody, cancellationToken);
        }

        logger.LogInformation(
            "[DEV EMAIL] To: {To}\nSubject: {Subject}\n----\n{TextBody}\n----{SavedTo}",
            message.To, message.Subject, message.TextBody, savedTo is null ? "" : $"\nHTML: {savedTo}");
    }
}

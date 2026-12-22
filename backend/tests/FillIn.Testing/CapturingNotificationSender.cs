using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using FillIn.Shared.Contracts;
using FillIn.Shared.Email;

namespace FillIn.Testing;

/// <summary>Keeps every SMS and email instead of sending it. For emails, Text is the plain-text version.</summary>
public sealed partial class CapturingNotificationSender : INotificationSender, IEmailSender
{
    private readonly ConcurrentQueue<(string To, string Text)> _sent = new();
    private readonly ConcurrentQueue<EmailMessage> _emails = new();

    /// <summary>Tests run as if an SMS provider were configured; <see cref="NoSmsSender"/> covers the case without one.</summary>
    public bool IsAvailable => true;

    public Task SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue((phoneNumber, message));
        return Task.CompletedTask;
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        _emails.Enqueue(message);
        _sent.Enqueue((message.To, message.TextBody));
        return Task.CompletedTask;
    }

    public string LastMessageTo(string destination) => _sent.Last(m => m.To == destination).Text;

    public EmailMessage LastEmailTo(string email) => _emails.Last(m => m.To == email);

    public int CountSentTo(string destination) => _sent.Count(m => m.To == destination);

    public string LastCodeSentTo(string destination)
    {
        var message = _sent.Last(m => m.To == destination);
        return SixDigits().Match(message.Text).Value;
    }

    [GeneratedRegex(@"\b\d{6}\b")]
    private static partial Regex SixDigits();
}

using System.Net.Http.Headers;
using System.Net.Http.Json;
using FillIn.Shared.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Notifications.Email;

/// <summary>Sends through Resend's REST API (POST /emails). Plain HttpClient: no SDK package.</summary>
internal sealed class ResendEmailSender(HttpClient http, IOptions<EmailOptions> options, ILogger<ResendEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.Resend.BaseUrl), "/emails"))
        {
            Content = JsonContent.Create(new
            {
                from = $"{settings.FromName} <{settings.FromAddress}>",
                to = new[] { message.To },
                subject = message.Subject,
                html = message.HtmlBody,
                text = message.TextBody,
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Resend.ApiKey);

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Resend rejected the email ({(int)response.StatusCode}): {detail}", null, response.StatusCode);
        }

        logger.LogInformation("Email \"{Subject}\" sent by Resend to {Domain}", message.Subject, SmtpEmailSender.DomainOf(message.To));
    }
}

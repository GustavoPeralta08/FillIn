using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Modules.Notifications.Email;
using FillIn.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;

namespace FillIn.Modules.Identity.Tests;

[Collection(ApiCollection.Name)]
public sealed class EmailTests(FillInApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task The_verification_email_shows_the_code_in_html_and_text()
    {
        var email = ApiTestExtensions.NewEmail();
        var client = await factory.CreateAuthenticatedClientAsync(email: email);

        (await client.PostAsJsonAsync("/api/auth/otp/request", new OtpRequest(OtpChannel.Email), ApiTestExtensions.Json))
            .EnsureSuccessStatusCode();

        var sent = factory.Notifications.LastEmailTo(email);
        var code = factory.Notifications.LastCodeSentTo(email);
        Assert.Matches(@"^\d{6}$", code);
        Assert.Contains(code, sent.Subject);
        Assert.Contains(code, sent.TextBody);
        Assert.Contains($">{code}</span>", sent.HtmlBody);
        Assert.Contains("FillIn", sent.HtmlBody);
        Assert.StartsWith("<!DOCTYPE html>", sent.HtmlBody);
    }

    [Fact]
    public async Task The_reset_email_has_a_button_to_the_player_app_by_default()
    {
        var email = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: email)).EnsureSuccessStatusCode();

        await _client.PostAsJsonAsync("/api/auth/password/forgot", new PasswordResetRequest(email), ApiTestExtensions.Json);

        var sent = factory.Notifications.LastEmailTo(email);
        Assert.Contains("http://localhost:4200/restablecer?identifier=", sent.TextBody);
        Assert.Contains("href=\"http://localhost:4200/restablecer?identifier=", sent.HtmlBody);
        Assert.Contains(WebUtility.HtmlEncode("Elegir contraseña nueva"), sent.HtmlBody);
        Assert.DoesNotContain("&token=", sent.HtmlBody);   // HTML-encoded as &amp;token=
    }

    [Fact]
    public async Task A_reset_asked_from_the_club_panel_links_to_the_panel()
    {
        var email = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: email)).EnsureSuccessStatusCode();

        var forgot = await _client.PostAsJsonAsync("/api/auth/password/forgot",
            new PasswordResetRequest(email, PasswordResetApp.Club), ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        Assert.Contains("http://localhost:4300/restablecer?identifier=", factory.Notifications.LastEmailTo(email).TextBody);
    }

    [Theory]
    [InlineData(EmailProvider.Log, "Production", false)]
    [InlineData(EmailProvider.Log, "Development", true)]
    [InlineData(EmailProvider.Smtp, "Production", false)]   // no host
    [InlineData(EmailProvider.Resend, "Production", false)] // no API key
    public void Email_settings_are_checked_at_startup(EmailProvider provider, string environment, bool valid)
    {
        var options = new EmailOptions { Provider = provider, FromAddress = "no-reply@fillin.com.ar" };

        var result = new EmailOptionsValidator(new FakeEnvironment(environment)).Validate(null, options);

        Assert.Equal(valid, result.Succeeded);
    }

    [Fact]
    public void A_complete_production_setup_passes()
    {
        var validator = new EmailOptionsValidator(new FakeEnvironment("Production"));
        var smtp = new EmailOptions { Provider = EmailProvider.Smtp, FromAddress = "no-reply@fillin.com.ar" };
        smtp.Smtp.Host = "smtp.example.com";
        var resend = new EmailOptions { Provider = EmailProvider.Resend, FromAddress = "no-reply@fillin.com.ar" };
        resend.Resend.ApiKey = "re_test";

        Assert.True(validator.Validate(null, smtp).Succeeded);
        Assert.True(validator.Validate(null, resend).Succeeded);
    }

    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "FillIn.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Testing;

namespace FillIn.Modules.Identity.Tests;

[Collection(ApiCollection.Name)]
public sealed partial class PasswordResetTests(FillInApiFactory factory)
{
    private const string NewPassword = "NuevaClave456";
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Reset_by_email_changes_the_password_and_ends_old_sessions()
    {
        var email = ApiTestExtensions.NewEmail();
        var registered = await _client.RegisterAsync(email: email);
        var oldSession = await registered.ReadTokensAsync();

        var forgot = await ForgotAsync(email);
        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        var token = TokenSentTo(email);

        var reset = await ResetAsync(email, token, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.LoginAsync(email, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.LoginAsync(email, ApiTestExtensions.Password)).StatusCode);
        var refresh = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(oldSession.RefreshToken), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Reset_by_phone_sends_an_sms_to_a_verified_phone()
    {
        var phone = ApiTestExtensions.NewPhone();
        // SMS links only go to a phone the owner proved is theirs (see PhoneVerificationOptionalTests).
        var owner = await factory.CreateAuthenticatedClientAsync(phone: phone);
        (await owner.PostAsJsonAsync("/api/auth/otp/request", new OtpRequest(OtpChannel.Phone), ApiTestExtensions.Json)).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync("/api/auth/otp/verify",
            new OtpVerifyRequest(OtpChannel.Phone, factory.Notifications.LastCodeSentTo(phone)), ApiTestExtensions.Json)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.OK, (await ForgotAsync(phone)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(phone, TokenSentTo(phone), NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.LoginAsync(phone, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task The_token_works_only_once()
    {
        var email = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: email)).EnsureSuccessStatusCode();
        await ForgotAsync(email);
        var token = TokenSentTo(email);

        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(email, token, NewPassword)).StatusCode);
        var again = await ResetAsync(email, token, "OtraClave789");

        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal("invalid_reset_token", await again.ReadErrorCodeAsync());
        Assert.Equal(HttpStatusCode.OK, (await _client.LoginAsync(email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Unknown_accounts_get_the_same_answer_and_no_message()
    {
        var known = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: known)).EnsureSuccessStatusCode();
        var unknown = ApiTestExtensions.NewEmail();

        var forKnown = await ForgotAsync(known);
        var forUnknown = await ForgotAsync(unknown);

        Assert.Equal(forKnown.StatusCode, forUnknown.StatusCode);
        Assert.Equal(await forKnown.Content.ReadAsStringAsync(), await forUnknown.Content.ReadAsStringAsync());
        Assert.Equal(0, factory.Notifications.CountSentTo(unknown));
    }

    [Fact]
    public async Task A_wrong_or_missing_token_is_rejected()
    {
        var email = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: email)).EnsureSuccessStatusCode();
        await ForgotAsync(email);

        var wrong = await ResetAsync(email, "not-a-real-token", NewPassword);
        var missing = await ResetAsync(email, null, NewPassword);
        var unknownUser = await ResetAsync(ApiTestExtensions.NewEmail(), TokenSentTo(email), NewPassword);

        foreach (var response in new[] { wrong, missing, unknownUser })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("invalid_reset_token", await response.ReadErrorCodeAsync());
        }

        Assert.Equal(HttpStatusCode.OK, (await _client.LoginAsync(email)).StatusCode);   // password untouched
    }

    [Fact]
    public async Task A_weak_new_password_is_rejected_and_the_token_stays_valid()
    {
        var email = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: email)).EnsureSuccessStatusCode();
        await ForgotAsync(email);
        var token = TokenSentTo(email);

        var weak = await ResetAsync(email, token, "corta");

        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal("weak_password", await weak.ReadErrorCodeAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(email, token, NewPassword)).StatusCode);
    }

    private Task<HttpResponseMessage> ForgotAsync(string identifier)
        => _client.PostAsJsonAsync("/api/auth/password/forgot", new PasswordResetRequest(identifier), ApiTestExtensions.Json);

    private Task<HttpResponseMessage> ResetAsync(string identifier, string? token, string password)
        => _client.PostAsJsonAsync("/api/auth/password/reset", new PasswordResetConfirmRequest(identifier, token, password), ApiTestExtensions.Json);

    private string TokenSentTo(string destination)
        => Uri.UnescapeDataString(TokenInLink().Match(factory.Notifications.LastMessageTo(destination)).Groups[1].Value);

    [GeneratedRegex(@"token=([^\s&]+)")]
    private static partial Regex TokenInLink();
}

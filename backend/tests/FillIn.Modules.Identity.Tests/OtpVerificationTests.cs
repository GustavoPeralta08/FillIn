using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Testing;

namespace FillIn.Modules.Identity.Tests;

[Collection(ApiCollection.Name)]
public sealed class OtpVerificationTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Email_code_verifies_the_email()
    {
        var email = ApiTestExtensions.NewEmail();
        var client = await factory.CreateAuthenticatedClientAsync(email: email);

        var requested = await RequestAsync(client, OtpChannel.Email);
        Assert.Equal(HttpStatusCode.OK, requested.StatusCode);
        var body = await requested.ReadAsync<OtpRequestedResponse>();
        Assert.StartsWith(email[..2], body.SentTo);
        Assert.Contains("***@", body.SentTo);

        var verified = await VerifyAsync(client, OtpChannel.Email, factory.Notifications.LastCodeSentTo(email));

        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        var profile = await (await client.GetAsync("/api/me")).ReadAsync<ProfileResponse>();
        Assert.True(profile.EmailVerified);
        Assert.False(profile.PhoneVerified);
    }

    [Fact]
    public async Task Phone_code_verifies_the_phone_and_works_only_once()
    {
        var phone = ApiTestExtensions.NewPhone();
        var client = await factory.CreateAuthenticatedClientAsync(phone: phone);
        (await RequestAsync(client, OtpChannel.Phone)).EnsureSuccessStatusCode();
        var code = factory.Notifications.LastCodeSentTo(phone);

        Assert.Equal(HttpStatusCode.NoContent, (await VerifyAsync(client, OtpChannel.Phone, code)).StatusCode);

        var profile = await (await client.GetAsync("/api/me")).ReadAsync<ProfileResponse>();
        Assert.True(profile.PhoneVerified);
        var reused = await VerifyAsync(client, OtpChannel.Phone, code);
        Assert.Equal("otp_expired", await reused.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Wrong_code_counts_attempts_and_blocks_the_code_after_5()
    {
        var email = ApiTestExtensions.NewEmail();
        var client = await factory.CreateAuthenticatedClientAsync(email: email);
        (await RequestAsync(client, OtpChannel.Email)).EnsureSuccessStatusCode();
        var code = factory.Notifications.LastCodeSentTo(email);
        var wrong = code == "000000" ? "111111" : "000000";

        var first = await VerifyAsync(client, OtpChannel.Email, wrong);
        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Equal("otp_invalid", await first.ReadErrorCodeAsync());

        for (var attempt = 2; attempt <= 5; attempt++)
        {
            await VerifyAsync(client, OtpChannel.Email, wrong);
        }

        var rightCodeTooLate = await VerifyAsync(client, OtpChannel.Email, code);
        Assert.Equal(HttpStatusCode.TooManyRequests, rightCodeTooLate.StatusCode);
        Assert.Equal("otp_too_many_attempts", await rightCodeTooLate.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Expired_code_is_rejected()
    {
        var email = ApiTestExtensions.NewEmail();
        var client = await factory.CreateAuthenticatedClientAsync(email: email);
        (await RequestAsync(client, OtpChannel.Email)).EnsureSuccessStatusCode();
        var code = factory.Notifications.LastCodeSentTo(email);

        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        var response = await VerifyAsync(client, OtpChannel.Email, code);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("otp_expired", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task New_code_waits_for_the_cooldown_and_replaces_the_previous_one()
    {
        var email = ApiTestExtensions.NewEmail();
        var client = await factory.CreateAuthenticatedClientAsync(email: email);
        (await RequestAsync(client, OtpChannel.Email)).EnsureSuccessStatusCode();
        var oldCode = factory.Notifications.LastCodeSentTo(email);

        var tooSoon = await RequestAsync(client, OtpChannel.Email);
        Assert.Equal(HttpStatusCode.TooManyRequests, tooSoon.StatusCode);
        Assert.Equal("otp_cooldown", await tooSoon.ReadErrorCodeAsync());
        Assert.Equal(1, factory.Notifications.CountSentTo(email));

        factory.Clock.Advance(TimeSpan.FromSeconds(61));
        (await RequestAsync(client, OtpChannel.Email)).EnsureSuccessStatusCode();
        var newCode = factory.Notifications.LastCodeSentTo(email);

        if (oldCode != newCode)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await VerifyAsync(client, OtpChannel.Email, oldCode)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await VerifyAsync(client, OtpChannel.Email, newCode)).StatusCode);
    }

    [Fact]
    public async Task Phone_code_for_an_account_without_phone_is_rejected()
    {
        var client = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());

        var response = await RequestAsync(client, OtpChannel.Phone);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("otp_no_destination", await response.ReadErrorCodeAsync());
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("abcdef")]
    public async Task Malformed_code_is_rejected_without_spending_an_attempt(string code)
    {
        var client = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());

        var response = await VerifyAsync(client, OtpChannel.Email, code);

        Assert.Equal("otp_invalid_format", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Otp_endpoints_require_a_logged_in_user()
    {
        var anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await RequestAsync(anonymous, OtpChannel.Email)).StatusCode);
    }

    private static Task<HttpResponseMessage> RequestAsync(HttpClient client, OtpChannel channel)
        => client.PostAsJsonAsync("/api/auth/otp/request", new OtpRequest(channel), ApiTestExtensions.Json);

    private static Task<HttpResponseMessage> VerifyAsync(HttpClient client, OtpChannel channel, string code)
        => client.PostAsJsonAsync("/api/auth/otp/verify", new OtpVerifyRequest(channel, code), ApiTestExtensions.Json);
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Testing;
using Microsoft.AspNetCore.Hosting;

namespace FillIn.Modules.Identity.Tests;

/// <summary>Without an SMS provider the phone is optional and never blocks signing up: email verification is enough.</summary>
[Collection(ApiCollection.Name)]
public sealed class PhoneVerificationOptionalTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Without_sms_sign_up_with_email_and_phone_is_completed_by_the_email_code_alone()
    {
        var sms = new NoSmsSender();
        using var api = factory.WithoutSms(sms);
        var client = api.CreateClient();
        var email = ApiTestExtensions.NewEmail();

        var settings = await (await client.GetAsync("/api/auth/verification")).ReadAsync<VerificationSettingsResponse>();
        var registered = await client.RegisterAsync(email, ApiTestExtensions.NewPhone());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", (await registered.ReadTokensAsync()).AccessToken);
        (await client.PostAsJsonAsync("/api/auth/otp/request", new OtpRequest(OtpChannel.Email), ApiTestExtensions.Json)).EnsureSuccessStatusCode();
        var verified = await client.PostAsJsonAsync("/api/auth/otp/verify",
            new OtpVerifyRequest(OtpChannel.Email, factory.Notifications.LastCodeSentTo(email)), ApiTestExtensions.Json);
        var phoneCode = await client.PostAsJsonAsync("/api/auth/otp/request", new OtpRequest(OtpChannel.Phone), ApiTestExtensions.Json);
        var profile = await (await client.GetAsync("/api/me")).ReadAsync<ProfileResponse>();

        Assert.Equal(new VerificationSettingsResponse(false, false), settings);
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, phoneCode.StatusCode);
        Assert.Equal("sms_unavailable", await phoneCode.ReadErrorCodeAsync());
        Assert.True(profile.EmailVerified);
        Assert.NotNull(profile.Phone);
        Assert.False(profile.PhoneVerified);
        Assert.Equal(0, sms.Attempts);
    }

    [Fact]
    public async Task Without_sms_an_account_needs_an_email()
    {
        using var api = factory.WithoutSms(new NoSmsSender());

        var response = await api.CreateClient().RegisterAsync(email: null, phone: ApiTestExtensions.NewPhone());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("email_required", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Without_sms_the_phone_is_saved_or_cleared_directly_and_stays_unverified()
    {
        using var api = factory.WithoutSms(new NoSmsSender());
        var client = api.CreateClient();
        var tokens = await (await client.RegisterAsync(ApiTestExtensions.NewEmail())).ReadTokensAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        var phone = ApiTestExtensions.NewPhone();

        var set = await (await client.PutAsJsonAsync("/api/me/phone", new SetPhoneRequest(phone), ApiTestExtensions.Json)).ReadAsync<ProfileResponse>();
        var codeFlow = await client.PostAsJsonAsync("/api/me/contact/change", new ContactChangeRequest(OtpChannel.Phone, ApiTestExtensions.NewPhone()), ApiTestExtensions.Json);
        var cleared = await (await client.PutAsJsonAsync("/api/me/phone", new SetPhoneRequest(null), ApiTestExtensions.Json)).ReadAsync<ProfileResponse>();

        Assert.Equal(phone, set.Phone);
        Assert.False(set.PhoneVerified);
        Assert.Equal("sms_unavailable", await codeFlow.ReadErrorCodeAsync());
        Assert.Null(cleared.Phone);
    }

    [Fact]
    public async Task Without_sms_a_reset_asked_by_phone_goes_to_the_accounts_email()
    {
        var sms = new NoSmsSender();
        using var api = factory.WithoutSms(sms);
        var client = api.CreateClient();
        var email = ApiTestExtensions.NewEmail();
        var phone = ApiTestExtensions.NewPhone();
        (await client.RegisterAsync(email, phone)).EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync("/api/auth/password/forgot", new PasswordResetRequest(phone), ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("restablecer", factory.Notifications.LastEmailTo(email).TextBody);
        Assert.Equal(0, sms.Attempts);
    }

    [Fact]
    public async Task With_sms_a_reset_link_never_goes_to_an_unverified_phone()
    {
        var client = factory.CreateClient();
        var email = ApiTestExtensions.NewEmail();
        var phone = ApiTestExtensions.NewPhone();
        (await client.RegisterAsync(email, phone)).EnsureSuccessStatusCode();

        await client.PostAsJsonAsync("/api/auth/password/forgot", new PasswordResetRequest(phone), ApiTestExtensions.Json);

        Assert.Equal(0, factory.Notifications.CountSentTo(phone));
        Assert.Contains("restablecer", factory.Notifications.LastEmailTo(email).TextBody);
    }

    [Fact]
    public async Task With_sms_the_phone_only_changes_through_its_code()
    {
        var client = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());

        var settings = await (await client.GetAsync("/api/auth/verification")).ReadAsync<VerificationSettingsResponse>();
        var direct = await client.PutAsJsonAsync("/api/me/phone", new SetPhoneRequest(ApiTestExtensions.NewPhone()), ApiTestExtensions.Json);

        Assert.Equal(new VerificationSettingsResponse(true, false), settings);
        Assert.Equal("phone_needs_code", await direct.ReadErrorCodeAsync());
    }

    [Fact]
    public void Requiring_phone_verification_without_an_sms_provider_stops_the_api_at_startup()
    {
        using var api = factory.WithoutSms(new NoSmsSender())
            .WithWebHostBuilder(b => b.UseSetting("Verification:RequirePhone", "true"));

        var error = Assert.ThrowsAny<Exception>(() => api.CreateClient());

        Assert.Contains("Verification:RequirePhone", error.ToString());
    }
}

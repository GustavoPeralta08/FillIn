using System.Net;
using System.Net.Http.Headers;
using FillIn.Modules.Identity.Contracts;
using FillIn.Testing;

namespace FillIn.Modules.Identity.Tests;

[Collection(ApiCollection.Name)]
public sealed class RegistrationTests(FillInApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Register_with_email_returns_tokens_and_an_unverified_player()
    {
        var email = ApiTestExtensions.NewEmail();

        var response = await _client.RegisterAsync(email: email);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var tokens = await response.ReadTokensAsync();
        Assert.False(string.IsNullOrEmpty(tokens.AccessToken));
        Assert.False(string.IsNullOrEmpty(tokens.RefreshToken));

        var profile = await GetProfileAsync(tokens.AccessToken);
        Assert.Equal(email, profile.Email);
        Assert.False(profile.EmailVerified);
        Assert.Null(profile.Phone);
        Assert.Equal(["player"], profile.Roles);
    }

    [Fact]
    public async Task Register_with_phone_only_normalizes_the_number()
    {
        var phone = ApiTestExtensions.NewPhone();
        var typed = $"{phone[..3]} 9 {phone[4..7]}-{phone[7..]}"; // "+54 9 351-xxxxxxx"

        var response = await _client.RegisterAsync(phone: typed);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var profile = await GetProfileAsync((await response.ReadTokensAsync()).AccessToken);
        Assert.Equal(phone, profile.Phone);
        Assert.Null(profile.Email);
    }

    [Fact]
    public async Task Register_without_email_or_phone_is_rejected()
    {
        var response = await _client.RegisterAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("email_or_phone_required", await response.ReadErrorCodeAsync());
    }

    [Theory]
    [InlineData("no-es-un-email")]
    [InlineData("juan@")]
    public async Task Register_with_invalid_email_is_rejected(string email)
    {
        var response = await _client.RegisterAsync(email: email);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_email", await response.ReadErrorCodeAsync());
    }

    [Theory]
    [InlineData("3511234567")]     // no country code
    [InlineData("+54 351 abc")]
    public async Task Register_with_invalid_phone_is_rejected(string phone)
    {
        var response = await _client.RegisterAsync(phone: phone);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_phone", await response.ReadErrorCodeAsync());
    }

    [Theory]
    [InlineData("corta1")]         // too short
    [InlineData("sinnumeros")]     // no digit
    public async Task Register_with_weak_password_is_rejected_in_spanish(string password)
    {
        var response = await _client.RegisterAsync(email: ApiTestExtensions.NewEmail(), password: password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("weak_password", await response.ReadErrorCodeAsync());
        Assert.Contains("La contraseña", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Register_with_taken_email_is_a_conflict_regardless_of_case()
    {
        var email = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: email)).EnsureSuccessStatusCode();

        var response = await _client.RegisterAsync(email: email.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("email_taken", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Register_with_taken_phone_is_a_conflict()
    {
        var phone = ApiTestExtensions.NewPhone();
        (await _client.RegisterAsync(phone: phone)).EnsureSuccessStatusCode();

        var response = await _client.RegisterAsync(email: ApiTestExtensions.NewEmail(), phone: phone);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("phone_taken", await response.ReadErrorCodeAsync());
    }

    private async Task<ProfileResponse> GetProfileAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProfileResponse>();
    }
}

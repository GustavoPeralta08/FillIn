using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FillIn.Modules.Identity.Contracts;
using FillIn.Testing;
using Microsoft.IdentityModel.JsonWebTokens;

namespace FillIn.Modules.Identity.Tests;

[Collection(ApiCollection.Name)]
public sealed class LoginTests(FillInApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Login_with_email_returns_a_15_minute_access_token_that_works()
    {
        var email = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: email)).EnsureSuccessStatusCode();

        var response = await _client.LoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tokens = await response.ReadTokensAsync();
        var jwt = new JsonWebToken(tokens.AccessToken);
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.IssuedAt);
        Assert.Contains(jwt.Claims, c => c.Type == "role" && c.Value == "player");

        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(me)).StatusCode);
    }

    [Fact]
    public async Task Login_with_phone_works()
    {
        var phone = ApiTestExtensions.NewPhone();
        (await _client.RegisterAsync(phone: phone)).EnsureSuccessStatusCode();

        var response = await _client.LoginAsync(phone);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_wrong_password_or_unknown_user_gives_the_same_error()
    {
        var email = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: email)).EnsureSuccessStatusCode();

        var wrongPassword = await _client.LoginAsync(email, "Incorrecta123");
        var unknownUser = await _client.LoginAsync(ApiTestExtensions.NewEmail());

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        Assert.Equal("invalid_credentials", await wrongPassword.ReadErrorCodeAsync());
        Assert.Equal("invalid_credentials", await unknownUser.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Account_is_locked_after_5_failed_attempts_even_with_the_right_password()
    {
        var email = ApiTestExtensions.NewEmail();
        (await _client.RegisterAsync(email: email)).EnsureSuccessStatusCode();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.LoginAsync(email, "Incorrecta123")).StatusCode);
        }

        var fifth = await _client.LoginAsync(email, "Incorrecta123");
        var withRightPassword = await _client.LoginAsync(email);

        Assert.Equal(HttpStatusCode.Locked, fifth.StatusCode);
        Assert.Equal(HttpStatusCode.Locked, withRightPassword.StatusCode);
        Assert.Equal("locked_out", await withRightPassword.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_reusing_an_old_one_ends_the_session()
    {
        var email = ApiTestExtensions.NewEmail();
        var first = await (await _client.RegisterAsync(email: email)).ReadTokensAsync();

        var refreshed = await RefreshAsync(first.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var second = await refreshed.ReadTokensAsync();
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);

        // Reusing the rotated token is treated as theft: it fails and revokes the newer one too.
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(first.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(second.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        var tokens = await (await _client.RegisterAsync(email: ApiTestExtensions.NewEmail())).ReadTokensAsync();

        var logout = await _client.PostAsJsonAsync("/api/auth/logout", new RefreshRequest(tokens.RefreshToken), ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(tokens.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Protected_endpoint_without_token_is_unauthorized()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/me")).StatusCode);
    }

    private Task<HttpResponseMessage> RefreshAsync(string refreshToken)
        => _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(refreshToken), ApiTestExtensions.Json);
}

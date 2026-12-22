using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Identity.Contracts;
using FillIn.Testing;

namespace FillIn.Modules.Identity.Tests;

/// <summary>Web clients keep the refresh token in an httpOnly cookie; native clients keep using the response body.</summary>
[Collection(ApiCollection.Name)]
public sealed class RefreshCookieTests(FillInApiFactory factory)
{
    private const string CookieName = "fillin_rt";

    [Fact]
    public async Task A_web_login_sets_an_httponly_secure_samesite_cookie_and_keeps_the_token_out_of_the_body()
    {
        var email = ApiTestExtensions.NewEmail();
        await WebClient().RegisterAsync(email);

        var response = await WebClient().LoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var setCookie = SetCookie(response);
        Assert.StartsWith($"{CookieName}=", setCookie);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", setCookie, StringComparison.OrdinalIgnoreCase);        // persistent: survives closing the browser
        var body = await response.ReadTokensAsync();
        Assert.Null(body.RefreshToken);                                                     // scripts never see it
        Assert.False(string.IsNullOrEmpty(body.AccessToken));
    }

    [Fact]
    public async Task Register_also_sets_the_cookie_for_web_clients()
    {
        var response = await WebClient().RegisterAsync(ApiTestExtensions.NewEmail());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.StartsWith($"{CookieName}=", SetCookie(response));
        Assert.Null((await response.ReadTokensAsync()).RefreshToken);
    }

    [Fact]
    public async Task A_native_client_without_the_header_still_gets_the_token_in_the_body_and_no_cookie()
    {
        var response = await factory.CreateClient().RegisterAsync(ApiTestExtensions.NewEmail());

        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.False(string.IsNullOrEmpty((await response.ReadTokensAsync()).RefreshToken));
    }

    [Fact]
    public async Task The_cookie_refreshes_the_session_and_rotates_each_time()
    {
        var first = CookieValue(await WebClient().RegisterAsync(ApiTestExtensions.NewEmail()));

        var refreshed = await RefreshWithCookieAsync(first);

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var second = CookieValue(refreshed);
        Assert.NotEqual(first, second);
        Assert.Null((await refreshed.ReadTokensAsync()).RefreshToken);

        // The rotated one is dead: using it again is theft, and ends the whole session.
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshWithCookieAsync(first)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshWithCookieAsync(second)).StatusCode);
    }

    [Fact]
    public async Task A_cookie_alone_is_not_enough_the_custom_header_defends_against_cross_site_requests()
    {
        var cookie = CookieValue(await WebClient().RegisterAsync(ApiTestExtensions.NewEmail()));

        // What a malicious page's form post would look like: the browser attaches the cookie, but no custom header.
        var forged = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh") { Content = JsonContent.Create(new RefreshRequest(null), options: ApiTestExtensions.Json) };
        forged.Headers.Add("Cookie", $"{CookieName}={cookie}");
        var response = await factory.CreateClient().SendAsync(forged);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RefreshWithCookieAsync(cookie)).StatusCode);   // the cookie itself was not burned
    }

    [Fact]
    public async Task Logout_revokes_the_session_and_clears_the_cookie()
    {
        var cookie = CookieValue(await WebClient().RegisterAsync(ApiTestExtensions.NewEmail()));

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout") { Content = JsonContent.Create(new RefreshRequest(null), options: ApiTestExtensions.Json) };
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        request.Headers.Add("X-FillIn-Client", "web");
        var response = await factory.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cleared = SetCookie(response);
        Assert.StartsWith($"{CookieName}=;", cleared);
        Assert.Contains("expires=Thu, 01 Jan 1970", cleared, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshWithCookieAsync(cookie)).StatusCode);
    }

    [Fact]
    public async Task Finishing_a_2fa_login_from_the_web_also_ends_with_the_cookie()
    {
        var email = ApiTestExtensions.NewEmail();
        var player = factory.CreateClient();
        player.UseBearer((await (await player.RegisterAsync(email)).ReadTokensAsync()).AccessToken);
        var setup = await (await player.PostAsJsonAsync("/api/auth/2fa/setup", new TwoFactorSetupRequest(null), ApiTestExtensions.Json)).ReadAsync<TwoFactorSetupResponse>();
        (await player.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorEnableRequest(null, Totp.Now(setup.SharedKey)), ApiTestExtensions.Json)).EnsureSuccessStatusCode();
        var challenge = await (await WebClient().LoginAsync(email)).ReadAsync<TwoFactorChallengeResponse>();

        var response = await WebClient().PostAsJsonAsync("/api/auth/2fa/login",
            new TwoFactorLoginRequest(challenge.ChallengeToken, Totp.Now(setup.SharedKey), null), ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith($"{CookieName}=", SetCookie(response));
        Assert.Null((await response.ReadTokensAsync()).RefreshToken);
    }

    private HttpClient WebClient()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-FillIn-Client", "web");
        return client;
    }

    private async Task<HttpResponseMessage> RefreshWithCookieAsync(string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh") { Content = JsonContent.Create(new RefreshRequest(null), options: ApiTestExtensions.Json) };
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        request.Headers.Add("X-FillIn-Client", "web");
        return await factory.CreateClient().SendAsync(request);
    }

    private static string SetCookie(HttpResponseMessage response) => response.Headers.GetValues("Set-Cookie").Single();

    private static string CookieValue(HttpResponseMessage response)
        => SetCookie(response).Split(';')[0][(CookieName.Length + 1)..];
}

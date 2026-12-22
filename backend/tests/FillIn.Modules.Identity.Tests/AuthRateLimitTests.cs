using System.Net;
using System.Net.Http.Json;
using FillIn.Testing;
using Microsoft.AspNetCore.Hosting;

namespace FillIn.Modules.Identity.Tests;

/// <summary>
/// Brute force: the endpoints that check a secret or send a code share a small per-IP budget; silent refresh has its
/// own, larger one, so many open tabs (or players behind one Wi-Fi) can't lock everyone out of logging in.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AuthRateLimitTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Login_attempts_over_the_per_ip_limit_get_429_but_refresh_keeps_its_own_budget()
    {
        using var throttled = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("AuthThrottling:RequestsPerMinutePerIp", "3");
            b.UseSetting("AuthThrottling:SessionRequestsPerMinutePerIp", "50");
        });
        var client = throttled.CreateClient();

        var logins = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            logins.Add((await client.PostAsJsonAsync("/api/auth/login", new { identifier = "nadie@fillin.test", password = "Incorrecta1" })).StatusCode);
        }

        var forgot = await client.PostAsJsonAsync("/api/auth/password/forgot", new { identifier = "nadie@fillin.test" });

        var refreshes = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            refreshes.Add((await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "no-existe" })).StatusCode);
        }

        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, logins.Take(3));
        Assert.Equal(HttpStatusCode.TooManyRequests, logins[3]);
        Assert.Equal(HttpStatusCode.TooManyRequests, forgot.StatusCode);       // password reset shares the login budget
        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, refreshes);
    }
}

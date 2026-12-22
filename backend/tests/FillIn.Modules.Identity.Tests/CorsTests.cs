using FillIn.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FillIn.Modules.Identity.Tests;

public sealed class CorsTests
{
    private const string Panel = "https://panel.fillin.test";
    private const string NativeIos = "capacitor://localhost";

    [Fact]
    public async Task In_production_only_the_configured_origins_are_allowed_with_credentials()
    {
        await using var app = await StartAsync(Environments.Production, [Panel + "/", NativeIos]);   // trailing slash is tolerated
        var client = app.GetTestClient();

        var panel = await PreflightAsync(client, Panel);
        var native = await PreflightAsync(client, NativeIos);
        var stranger = await PreflightAsync(client, "https://evil.example");

        Assert.Equal(Panel, panel.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", panel.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        Assert.Equal(NativeIos, native.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False(stranger.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task In_production_without_a_list_no_origin_is_allowed()
    {
        await using var app = await StartAsync(Environments.Production, []);

        var response = await PreflightAsync(app.GetTestClient(), Panel);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task In_production_unlisted_headers_and_methods_fail_the_preflight()
    {
        await using var app = await StartAsync(Environments.Production, [Panel]);
        var client = app.GetTestClient();

        var badHeader = await PreflightAsync(client, Panel, headers: "x-custom-evil");
        var okHeaders = await PreflightAsync(client, Panel, headers: "authorization,content-type,x-fillin-client");

        // The browser blocks a request whose headers the server didn't list in Access-Control-Allow-Headers.
        Assert.DoesNotContain("x-custom-evil", AllowedHeaders(badHeader), StringComparer.OrdinalIgnoreCase);
        Assert.Contains("x-fillin-client", AllowedHeaders(okHeaders), StringComparer.OrdinalIgnoreCase);
        Assert.Contains("authorization", AllowedHeaders(okHeaders), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task In_development_local_origins_on_any_port_are_allowed_including_credentials_for_the_refresh_cookie()
    {
        await using var app = await StartAsync(Environments.Development, []);
        var client = app.GetTestClient();

        foreach (var origin in new[] { "http://localhost:4200", "http://localhost:4301", "http://127.0.0.1:4200", NativeIos })
        {
            var response = await PreflightAsync(client, origin);
            Assert.Equal(origin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
            Assert.Equal("true", response.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        }
    }

    [Fact]
    public async Task In_development_other_sites_are_still_refused()
    {
        await using var app = await StartAsync(Environments.Development, []);
        var client = app.GetTestClient();

        foreach (var origin in new[] { "https://evil.example", "http://localhost.evil.example", "capacitor://evil.example" })
        {
            Assert.False((await PreflightAsync(client, origin)).Headers.Contains("Access-Control-Allow-Origin"), origin);
        }
    }

    [Theory]
    [InlineData("*")]
    [InlineData("https://*.fillin.com")]
    [InlineData("https://app.fillin.com/some/path")]
    [InlineData("not an origin")]
    public async Task Wildcards_paths_and_garbage_in_the_list_stop_the_app_from_starting(string origin)
    {
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await StartAsync(Environments.Production, [origin]));
    }

    private static string[] AllowedHeaders(HttpResponseMessage response)
        => response.Headers.TryGetValues("Access-Control-Allow-Headers", out var values)
            ? string.Join(',', values).Split(',', StringSplitOptions.TrimEntries)
            : [];

    private static async Task<WebApplication> StartAsync(string environment, string[] origins)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(origins.Select((o, i) => new KeyValuePair<string, string?>($"Cors:AllowedOrigins:{i}", o)));
        builder.Services.AddFillInCors(builder.Configuration, builder.Environment);
        var app = builder.Build();
        app.UseFillInCors();
        app.MapGet("/api/ping", () => "pong");
        await app.StartAsync();
        return app;
    }

    private static Task<HttpResponseMessage> PreflightAsync(HttpClient client, string origin, string headers = "content-type")
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/ping");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", headers);
        return client.SendAsync(request);
    }
}

using System.Net;
using FillIn.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FillIn.Modules.Identity.Tests;

/// <summary>Behind the VPS reverse proxy: trusted X-Forwarded-* only from known proxies, and HTTPS-only outside Development.</summary>
public sealed class ReverseProxyTests
{
    private const string ProxyIp = "10.0.0.2";

    [Fact]
    public async Task A_known_proxy_passes_on_the_real_client_ip_and_https()
    {
        await using var app = await StartAsync(Environments.Production, new()
        {
            ["ReverseProxy:Enabled"] = "true",
            ["ReverseProxy:KnownProxies:0"] = ProxyIp,
        }, remoteIp: ProxyIp);

        var body = await SendAsync(app, "http://api.fillin.test/api/whoami", forwardedFor: "203.0.113.7", proto: "https");

        Assert.Equal("203.0.113.7|https", body);
    }

    [Fact]
    public async Task Through_the_edge_proxy_and_the_frontend_nginx_the_client_ip_and_https_survive()
    {
        // Production layout (DEPLOY.md): Coolify's proxy (TLS) -> the app's nginx -> API, both in Docker networks.
        await using var app = await StartAsync(Environments.Production, new()
        {
            ["ReverseProxy:Enabled"] = "true",
            ["ReverseProxy:KnownNetworks:0"] = "10.0.0.0/8",
            ["ReverseProxy:KnownNetworks:1"] = "172.16.0.0/12",
            ["ReverseProxy:ForwardLimit"] = "2",
        }, remoteIp: "172.18.0.5");

        // The edge proxy (10.0.1.4) added the client; nginx appended the edge proxy and passed its https on.
        var body = await SendAsync(app, "http://app.fillin.test/api/whoami", forwardedFor: "203.0.113.7, 10.0.1.4", proto: "https");

        Assert.Equal("203.0.113.7|https", body);
    }

    [Fact]
    public async Task Forwarded_headers_from_an_unknown_address_are_ignored()
    {
        await using var app = await StartAsync(Environments.Production, new()
        {
            ["ReverseProxy:Enabled"] = "true",
            ["ReverseProxy:KnownProxies:0"] = ProxyIp,
            ["Https:Enforce"] = "false",
        }, remoteIp: "198.51.100.9");

        var body = await SendAsync(app, "http://api.fillin.test/api/whoami", forwardedFor: "1.2.3.4", proto: "https");

        Assert.Equal("198.51.100.9|http", body);   // a spoofed client IP can't dodge the rate limiter
    }

    [Fact]
    public async Task Outside_development_plain_http_is_redirected_to_https_except_the_health_check()
    {
        await using var app = await StartAsync(Environments.Production, new(), remoteIp: "198.51.100.9");
        var client = app.GetTestClient();

        var api = await client.GetAsync("http://api.fillin.test/api/whoami");
        var health = await client.GetAsync("http://api.fillin.test/health");

        Assert.Equal(HttpStatusCode.TemporaryRedirect, api.StatusCode);
        Assert.Equal("https://api.fillin.test/api/whoami", api.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task Https_requests_get_hsts()
    {
        await using var app = await StartAsync(Environments.Production, new(), remoteIp: "198.51.100.9");

        var response = await app.GetTestClient().GetAsync("https://api.fillin.test/api/whoami");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("max-age=31536000", response.Headers.GetValues("Strict-Transport-Security").Single());
    }

    private static async Task<string> SendAsync(WebApplication app, string url, string forwardedFor, string proto)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        request.Headers.Add("X-Forwarded-Proto", proto);
        var response = await app.GetTestClient().SendAsync(request);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<WebApplication> StartAsync(string environment, Dictionary<string, string?> settings, string remoteIp)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddFillInReverseProxy(builder.Configuration, builder.Environment);
        var app = builder.Build();
        // TestServer has no real connection: give every request the address it would arrive from.
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp);
            return next();
        });
        app.UseFillInReverseProxy(app.Configuration, app.Environment);
        app.MapGet("/api/whoami", (HttpContext http) => $"{http.Connection.RemoteIpAddress}|{http.Request.Scheme}");
        app.MapGet("/health", () => "OK");
        await app.StartAsync();
        return app;
    }
}

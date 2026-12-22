using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FillIn.Shared.Http;

/// <summary>
/// "ReverseProxy" section: the API runs behind nginx/Caddy on the VPS, which terminates TLS and forwards plain HTTP.
/// With it enabled the API trusts X-Forwarded-For/-Proto/-Host, but only from the listed proxies, so the real client
/// IP reaches the rate limiter and the request counts as HTTPS.
/// </summary>
public sealed class ReverseProxySettings
{
    public const string Section = "ReverseProxy";

    public bool Enabled { get; set; }

    /// <summary>Proxy IPs that may set X-Forwarded-*. Loopback is always trusted.</summary>
    public string[] KnownProxies { get; set; } = [];

    /// <summary>Proxy networks in CIDR (e.g. the Docker network "172.18.0.0/16").</summary>
    public string[] KnownNetworks { get; set; } = [];

    /// <summary>How many proxies in a row to unwrap (1: one nginx in front of the API).</summary>
    public int ForwardLimit { get; set; } = 1;
}

/// <summary>"Https" section: HTTPS-only outside Development (redirect + HSTS).</summary>
public sealed class HttpsSettings
{
    public const string Section = "Https";

    /// <summary>Redirect HTTP to HTTPS and send HSTS. Null: on in every environment except Development.</summary>
    public bool? Enforce { get; set; }

    /// <summary>The public HTTPS port to redirect to (the proxy's, normally 443).</summary>
    public int Port { get; set; } = 443;

    public TimeSpan HstsMaxAge { get; set; } = TimeSpan.FromDays(365);
}

public static class ReverseProxyExtensions
{
    /// <summary>Paths reachable over plain HTTP: health checks from Docker / the proxy inside the private network.</summary>
    private static readonly PathString[] PlainHttpPaths = ["/health"];

    public static IServiceCollection AddFillInReverseProxy(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var proxy = configuration.GetSection(ReverseProxySettings.Section).Get<ReverseProxySettings>() ?? new ReverseProxySettings();
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            options.ForwardLimit = proxy.ForwardLimit;
            foreach (var ip in proxy.KnownProxies.Where(p => !string.IsNullOrWhiteSpace(p)))
            {
                options.KnownProxies.Add(IPAddress.TryParse(ip.Trim(), out var address)
                    ? address
                    : throw new InvalidOperationException($"ReverseProxy:KnownProxies contains '{ip}', which is not an IP address."));
            }

            foreach (var cidr in proxy.KnownNetworks.Where(n => !string.IsNullOrWhiteSpace(n)))
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.TryParse(cidr.Trim(), out var network)
                    ? network
                    : throw new InvalidOperationException($"ReverseProxy:KnownNetworks contains '{cidr}', which is not a CIDR network."));
            }
        });

        var https = configuration.GetSection(HttpsSettings.Section).Get<HttpsSettings>() ?? new HttpsSettings();
        services.AddHttpsRedirection(options => options.HttpsPort = https.Port);
        services.AddHsts(options =>
        {
            options.MaxAge = https.HstsMaxAge;
            options.IncludeSubDomains = true;
        });
        return services;
    }

    /// <summary>First in the pipeline: unwraps X-Forwarded-*, then enforces HTTPS (except for the health check).</summary>
    public static IApplicationBuilder UseFillInReverseProxy(this IApplicationBuilder app, IConfiguration configuration, IHostEnvironment environment)
    {
        var proxy = configuration.GetSection(ReverseProxySettings.Section).Get<ReverseProxySettings>() ?? new ReverseProxySettings();
        if (proxy.Enabled) app.UseForwardedHeaders();

        var https = configuration.GetSection(HttpsSettings.Section).Get<HttpsSettings>() ?? new HttpsSettings();
        if (https.Enforce ?? !environment.IsDevelopment())
        {
            app.UseWhen(
                context => !PlainHttpPaths.Any(p => context.Request.Path.StartsWithSegments(p)),
                branch => branch.UseHsts().UseHttpsRedirection());
        }

        return app;
    }
}

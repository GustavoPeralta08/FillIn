using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FillIn.Shared.Http;

/// <summary>"Cors" section: which browser origins may call the API (web panel, web app, native app).</summary>
public sealed class CorsSettings
{
    public const string Section = "Cors";

    /// <summary>
    /// Exact origins, no path and no wildcard: "https://app.fillin.com", "https://panel.fillin.com", and the native
    /// app's own origins ("capacitor://localhost" on iOS, "https://localhost" on Android). In Development they are added to the local dev origins.
    /// </summary>
    public string[] AllowedOrigins { get; set; } = [];
}

public static class CorsExtensions
{
    public const string PolicyName = "FillIn";

    /// <summary>The headers a browser client may send. Anything else fails the preflight.</summary>
    internal static readonly string[] AllowedHeaders = ["Authorization", "Content-Type", "Accept", "X-FillIn-Client"];

    internal static readonly string[] AllowedMethods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    /// <summary>
    /// Production (any non-Development environment): only the origins listed in configuration, never a wildcard; no list
    /// means no cross-origin access at all. Development: the listed origins plus loopback origins on any port (the
    /// Angular dev servers move between ports) and the native app's dev origins. Nothing else.
    /// </summary>
    public static IServiceCollection AddFillInCors(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var origins = Normalize(configuration.GetSection(CorsSettings.Section).Get<CorsSettings>()?.AllowedOrigins ?? []);

        services.AddCors(options => options.AddPolicy(PolicyName, policy =>
        {
            if (environment.IsDevelopment())
            {
                policy.SetIsOriginAllowed(origin => origins.Contains(origin, StringComparer.OrdinalIgnoreCase) || IsLocalDevOrigin(origin))
                    .WithHeaders(AllowedHeaders)
                    .WithMethods(AllowedMethods)
                    .AllowCredentials();
                return;
            }

            if (origins.Length == 0) return;

            policy.WithOrigins(origins)
                .WithHeaders(AllowedHeaders)
                .WithMethods(AllowedMethods)
                .AllowCredentials()
                .SetPreflightMaxAge(TimeSpan.FromHours(1));
        }));

        return services;
    }

    public static IApplicationBuilder UseFillInCors(this IApplicationBuilder app) => app.UseCors(PolicyName);

    /// <summary>Loopback web origins (any port) and the Capacitor app's origins. Development only.</summary>
    internal static bool IsLocalDevOrigin(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme is "capacitor" or "ionic") return uri.Host == "localhost";
        return (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.IsLoopback;
    }

    /// <summary>Trims, drops trailing slashes and refuses anything that isn't a plain origin (wildcards, paths).</summary>
    private static string[] Normalize(IEnumerable<string> configured)
    {
        var origins = new List<string>();
        foreach (var raw in configured.Where(o => !string.IsNullOrWhiteSpace(o)))
        {
            var origin = raw.Trim().TrimEnd('/');
            if (origin.Contains('*') || !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                || uri.AbsolutePath != "/" || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new InvalidOperationException(
                    $"Cors:AllowedOrigins contains '{raw}', which is not an origin. Use exact origins like https://app.fillin.com (no wildcard, no path).");
            }

            origins.Add(origin);
        }

        return origins.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}

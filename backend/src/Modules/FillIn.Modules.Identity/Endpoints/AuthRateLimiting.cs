using System.Threading.RateLimiting;
using FillIn.Modules.Identity.Options;
using FillIn.Shared.Results;
using FillIn.Shared.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Identity.Endpoints;

/// <summary>
/// Per-IP throttling for /api/auth (brute force, OTP spam). Complements the per-account lockout.
/// Behind a reverse proxy, enable forwarded headers so RemoteIpAddress is the real client.
/// </summary>
internal static class AuthRateLimiting
{
    /// <summary>Login, registration, password reset, 2FA and OTP: anything that checks a secret or sends a code.</summary>
    public const string PolicyName = "identity-auth";

    /// <summary>Silent refresh and logout (rotated refresh token in the httpOnly cookie).</summary>
    public const string SessionPolicyName = "identity-session";

    public static void Configure(RateLimiterOptions options)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, ct) =>
        {
            var problem = Error.TooManyRequests("rate_limited", "Hiciste demasiados intentos. Esperá un minuto y probá de nuevo.")
                .ToProblem();
            await problem.ExecuteAsync(context.HttpContext);
        };

        options.AddPolicy(PolicyName, http =>
        {
            var settings = http.RequestServices.GetRequiredService<IOptions<AuthThrottlingOptions>>().Value;
            var clientIp = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(clientIp, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = settings.RequestsPerMinutePerIp,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
        });

        options.AddPolicy(SessionPolicyName, http =>
        {
            var settings = http.RequestServices.GetRequiredService<IOptions<AuthThrottlingOptions>>().Value;
            var clientIp = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(clientIp, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = settings.SessionRequestsPerMinutePerIp,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
        });
    }
}

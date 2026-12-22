using FillIn.Modules.Identity.Application;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Options;
using FillIn.Shared.Contracts;
using Microsoft.Extensions.Options;
using FillIn.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FillIn.Modules.Identity.Endpoints;

internal static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth")
            .WithTags("Auth")
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        auth.MapPost("/register", async (RegisterRequest request, HttpContext http, AuthService service, RefreshCookie cookie, CancellationToken ct) =>
            (await service.RegisterAsync(request, ct)).ToHttpResult(tokens => Results.Created("/api/me", cookie.Deliver(http, tokens))));

        // 200 with tokens, or 202 with a challenge when a second step (authenticator code, or 2FA setup) is needed first.
        auth.MapPost("/login", async (LoginRequest request, HttpContext http, AuthService service, RefreshCookie cookie, CancellationToken ct) =>
            (await service.LoginAsync(request, ct)).ToHttpResult(outcome => outcome.Challenge is { } challenge
                ? Results.Json(challenge, statusCode: StatusCodes.Status202Accepted)
                : Results.Ok(cookie.Deliver(http, outcome.Tokens!))));

        // Web: the refresh token comes in the cookie (and the X-FillIn-Client header). Native: in the body.
        auth.MapPost("/refresh", async (RefreshRequest request, HttpContext http, TokenService service, RefreshCookie cookie, CancellationToken ct) =>
            (await service.RefreshAsync(cookie.Read(http.Request, request.RefreshToken), ct)).ToHttpResult(tokens => Results.Ok(cookie.Deliver(http, tokens))))
            .RequireRateLimiting(AuthRateLimiting.SessionPolicyName);

        auth.MapPost("/logout", async (RefreshRequest request, HttpContext http, TokenService service, RefreshCookie cookie, CancellationToken ct) =>
        {
            await service.RevokeAsync(cookie.Read(http.Request, request.RefreshToken), ct);
            cookie.Clear(http);
            return Results.NoContent();
        }).RequireRateLimiting(AuthRateLimiting.SessionPolicyName);

        // Forgot password. The request always answers the same, so it can't reveal which accounts exist.
        auth.MapPost("/password/forgot", async (PasswordResetRequest request, PasswordResetService service, CancellationToken ct) =>
            (await service.RequestAsync(request, ct)).ToHttpResult(Results.Ok));

        auth.MapPost("/password/reset", async (PasswordResetConfirmRequest request, PasswordResetService service, CancellationToken ct) =>
            (await service.ConfirmAsync(request, ct)).ToHttpResult(Results.NoContent));

        // Two-factor authentication (TOTP). Setup and enable also work with the challenge of a login that is waiting for them.
        var twoFactor = auth.MapGroup("/2fa");

        twoFactor.MapPost("/login", async (TwoFactorLoginRequest request, HttpContext http, TwoFactorService service, RefreshCookie cookie, CancellationToken ct) =>
            (await service.LoginAsync(request, ct)).ToHttpResult(tokens => Results.Ok(cookie.Deliver(http, tokens))));

        twoFactor.MapGet("/", async (HttpContext http, TwoFactorService service) =>
            (await service.StatusAsync(http.User.GetUserId())).ToHttpResult(Results.Ok)).RequireAuthorization();

        twoFactor.MapPost("/setup", async (TwoFactorSetupRequest request, HttpContext http, TwoFactorService service, CancellationToken ct) =>
            (await service.SetupAsync(SignedInUser(http), request, ct)).ToHttpResult(Results.Ok));

        twoFactor.MapPost("/enable", async (TwoFactorEnableRequest request, HttpContext http, TwoFactorService service, RefreshCookie cookie, CancellationToken ct) =>
            (await service.EnableAsync(SignedInUser(http), request, ct)).ToHttpResult(enabled =>
                Results.Ok(enabled with { Tokens = enabled.Tokens is { } tokens ? cookie.Deliver(http, tokens) : null })));

        twoFactor.MapPost("/disable", async (TwoFactorDisableRequest request, HttpContext http, TwoFactorService service, CancellationToken ct) =>
            (await service.DisableAsync(http.User.GetUserId(), request, ct)).ToHttpResult(Results.NoContent)).RequireAuthorization();

        // Local testing shortcut: skips the 2FA step of a login. Not mapped at all outside Development (404 there).
        if (app.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            twoFactor.MapPost("/dev-skip", async (TwoFactorDevSkipRequest request, HttpContext http, TwoFactorService service, RefreshCookie cookie, CancellationToken ct) =>
                (await service.SkipInDevelopmentAsync(request.ChallengeToken, ct)).ToHttpResult(tokens => Results.Ok(cookie.Deliver(http, tokens))));
        }

        // Public: what sign-up asks for (is the phone verified by SMS, and is that step required?).
        auth.MapGet("/verification", (INotificationSender sms, IOptions<VerificationOptions> options) =>
            Results.Ok(new VerificationSettingsResponse(sms.IsAvailable, sms.IsAvailable && options.Value.RequirePhone)));

        var otp = auth.MapGroup("/otp").RequireAuthorization();

        otp.MapPost("/request", async (OtpRequest request, HttpContext http, OtpService service, CancellationToken ct) =>
            (await service.RequestAsync(http.User.GetUserId(), request.Channel, ct)).ToHttpResult(Results.Ok));

        otp.MapPost("/verify", async (OtpVerifyRequest request, HttpContext http, OtpService service, CancellationToken ct) =>
            (await service.VerifyAsync(http.User.GetUserId(), request.Channel, request.Code, ct)).ToHttpResult(Results.NoContent));

        // Social login, prepared but not implemented.
        // TODO (Google / Apple): the app signs in with the provider's native SDK and posts the
        // ID token here. Then: validate it against the provider's public keys (issuer, audience =
        // our client id, expiry), take its "sub" as the provider key, find the user through
        // identity.user_logins (UserManager.FindByLoginAsync), or create/link one with
        // UserManager.AddLoginAsync, and finish with TokenService.IssueAsync.
        auth.MapPost("/external/{provider}", (string provider, ExternalLoginRequest request) =>
            provider is "google" or "apple"
                ? IdentityErrors.ExternalLoginNotAvailable.ToProblem()
                : Results.NotFound());
    }

    private static Guid? SignedInUser(HttpContext http)
        => http.User.Identity?.IsAuthenticated == true ? http.User.GetUserId() : null;
}

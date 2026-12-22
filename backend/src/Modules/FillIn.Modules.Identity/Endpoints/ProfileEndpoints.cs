using FillIn.Modules.Identity.Application;
using FillIn.Modules.Identity.Contracts;
using FillIn.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace FillIn.Modules.Identity.Endpoints;

internal static class ProfileEndpoints
{
    public static void MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/me").WithTags("Profile").RequireAuthorization();

        me.MapGet("/", async (HttpContext http, ProfileService service) =>
            (await service.GetAsync(http.User.GetUserId())).ToHttpResult(Results.Ok));

        me.MapPut("/", async (UpdateProfileRequest request, HttpContext http, ProfileService service) =>
            (await service.UpdateAsync(http.User.GetUserId(), request)).ToHttpResult(Results.Ok));

        // Profile photo: multipart upload (field "file": JPG, PNG or WebP, up to Profile:Avatar:MaxBytes). Bearer API,
        // so no antiforgery cookie. The new URL reaches the session's "picture" claim on the next token refresh.
        me.MapPost("/avatar", async (IFormFile? file, HttpContext http, AvatarService service, CancellationToken ct) =>
            {
                if (file is null) return IdentityErrors.AvatarRequired.ToProblem();
                await using var content = file.OpenReadStream();
                return (await service.SetAsync(http.User.GetUserId(), content, file.Length, ct)).ToHttpResult(Results.Ok);
            })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(8 * 1024 * 1024));   // hard cap before reading; the real limit is Profile:Avatar:MaxBytes

        me.MapDelete("/avatar", async (HttpContext http, AvatarService service) =>
            (await service.RemoveAsync(http.User.GetUserId())).ToHttpResult(Results.Ok));

        // Codes go to someone's inbox or phone: throttled like the auth endpoints.
        me.MapPost("/contact/change", async (ContactChangeRequest request, HttpContext http, ProfileService service, CancellationToken ct) =>
                (await service.RequestContactChangeAsync(http.User.GetUserId(), request, ct)).ToHttpResult(Results.Ok))
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        // Without an SMS provider the phone is optional contact data: set or clear it directly (unverified).
        me.MapPut("/phone", async (SetPhoneRequest request, HttpContext http, ProfileService service, CancellationToken ct) =>
            (await service.SetPhoneAsync(http.User.GetUserId(), request, ct)).ToHttpResult(Results.Ok));

        me.MapPost("/contact/confirm", async (ContactChangeConfirmRequest request, HttpContext http, ProfileService service, CancellationToken ct) =>
                (await service.ConfirmContactChangeAsync(http.User.GetUserId(), request, ct)).ToHttpResult(Results.Ok))
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        me.MapPut("/padel-category", async (UpdatePadelCategoryRequest request, HttpContext http, ProfileService service) =>
            (await service.SetPadelCategoryAsync(http.User.GetUserId(), request.PadelCategory)).ToHttpResult(Results.Ok));

        me.MapPut("/payment-alias", async (UpdatePaymentAliasRequest request, HttpContext http, ProfileService service) =>
            (await service.SetPaymentAliasAsync(http.User.GetUserId(), request.PaymentAlias)).ToHttpResult(Results.Ok));
    }
}

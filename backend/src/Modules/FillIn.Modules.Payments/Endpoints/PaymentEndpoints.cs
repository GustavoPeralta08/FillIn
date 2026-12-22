using System.Text.Json;
using FillIn.Modules.Payments.Application;
using FillIn.Modules.Payments.MercadoPago;
using FillIn.Shared.Http;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Payments.Endpoints;

internal static class PaymentEndpoints
{
    public const string WebhookRoute = "/api/payments/webhooks/mercadopago";

    public static void MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var payments = app.MapGroup("/api/payments").WithTags("Payments");

        // Public: whether the app can offer "pay online" (the collector's credentials are loaded).
        payments.MapGet("/availability", (Routing.IPaymentRouting routing, IOptions<MercadoPagoOptions> options) =>
                Results.Ok(new PaymentAvailabilityResponse(routing.OnlinePaymentsConfigured, options.Value.UseSandbox)))
            .AllowAnonymous();

        // Club panel: where to send the club_admin to connect their Mercado Pago account.
        payments.MapGet("/mercadopago/connect-url", async (Guid clubId, HttpContext http, ConnectionService service, CancellationToken ct) =>
                (await service.GetAuthorizationUrlAsync(clubId, http.User.GetUserId(), ct))
                    .ToHttpResult(url => Results.Ok(new { authorizationUrl = url })))
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.ClubAdmin));

        // Club panel: is the club's Mercado Pago account connected?
        payments.MapGet("/mercadopago/connection", async (Guid clubId, HttpContext http, ConnectionService service, CancellationToken ct) =>
                (await service.GetStatusAsync(clubId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok))
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.ClubAdmin));

        // Mercado Pago redirects the browser here; the signed "state" says which club and user.
        payments.MapGet("/mercadopago/oauth-callback", async (string? code, string? state, ConnectionService service,
                IOptions<MercadoPagoOptions> options, CancellationToken ct) =>
            {
                var result = await service.CompleteAsync(code, state, ct);
                var panel = options.Value.PanelReturnUrl;
                if (string.IsNullOrEmpty(panel))
                {
                    return result.ToHttpResult(clubId => Results.Ok(new { clubId, connected = true }));
                }

                return result.IsSuccess
                    ? Results.Redirect($"{panel}?mercadoPago=connected&clubId={result.Value}")
                    : Results.Redirect($"{panel}?mercadoPago=error&code={result.Error.Code}");
            })
            .AllowAnonymous();

        payments.MapPost("/checkout", async (CheckoutRequest request, HttpContext http, CheckoutService service, CancellationToken ct) =>
                (await service.CreateAsync(http.User.GetUserId(), request, ct))
                    .ToHttpResult(checkout => Results.Created($"/api/payments/{checkout.PaymentId}", checkout)))
            .RequireAuthorization();

        // Called by Mercado Pago. Any 2xx stops its retries; 401 for bad signatures; errors → 500 → retried.
        app.MapPost(WebhookRoute, async (HttpRequest request, WebhookProcessor processor, CancellationToken ct) =>
            {
                var input = await ReadWebhookAsync(request, ct);
                var outcome = await processor.ProcessAsync(input, ct);
                return outcome == WebhookOutcome.InvalidSignature ? Results.Unauthorized() : Results.Ok();
            })
            .AllowAnonymous()
            .WithTags("Payments");
    }

    private static async Task<WebhookInput> ReadWebhookAsync(HttpRequest request, CancellationToken ct)
    {
        string? notificationId = null, type = request.Query["type"], sellerUserId = null, dataId = request.Query["data.id"];
        try
        {
            using var body = await JsonDocument.ParseAsync(request.Body, cancellationToken: ct);
            var root = body.RootElement;
            notificationId = Text(root, "id");
            type ??= Text(root, "type");
            sellerUserId = Text(root, "user_id");
            if (dataId is null && root.TryGetProperty("data", out var data))
            {
                dataId = Text(data, "id");
            }
        }
        catch (JsonException)
        {
            // Malformed body: the signature check (which uses the query string) still decides.
        }

        return new WebhookInput(notificationId, type, sellerUserId, dataId,
            request.Headers["x-signature"], request.Headers["x-request-id"]);
    }

    /// <summary>Mercado Pago sends some ids as numbers and others as strings.</summary>
    private static string? Text(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            }
            : null;
}

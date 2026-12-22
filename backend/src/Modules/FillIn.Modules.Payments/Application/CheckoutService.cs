using System.Globalization;
using FillIn.Modules.Payments.Domain;
using FillIn.Modules.Payments.MercadoPago;
using FillIn.Modules.Payments.Persistence;
using FillIn.Modules.Payments.Routing;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using FillIn.Shared.Time;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Payments.Application;

public sealed record CheckoutRequest(Guid? BookingId);

/// <param name="CheckoutUrl">Mercado Pago's checkout page (sandbox while testing). Open it in the browser.</param>
public sealed record CheckoutResponse(Guid PaymentId, string CheckoutUrl, decimal Amount, DateTimeOffset PayBefore);

/// <param name="Online">Whether players can pay through Mercado Pago right now.</param>
/// <param name="Sandbox">True while payments are tests: no real money moves.</param>
public sealed record PaymentAvailabilityResponse(bool Online, bool Sandbox);

/// <summary>
/// Creates a Checkout Pro preference in the club's account, with FillIn's commission as
/// marketplace_fee. The player pays on Mercado Pago's page: card data never reaches FillIn.
/// </summary>
internal sealed class CheckoutService(
    PaymentsDbContext db,
    IBookingPayments bookings,
    IClubsCatalog clubs,
    IMercadoPagoClient mercadoPago,
    IPaymentRouting routing,
    IOptions<MercadoPagoOptions> mercadoPagoOptions,
    TimeProvider clock,
    ILogger<CheckoutService> logger)
{
    private static readonly CultureInfo SpanishArgentina = CultureInfo.GetCultureInfo("es-AR");

    public async Task<Result<CheckoutResponse>> CreateAsync(Guid payerUserId, CheckoutRequest request, CancellationToken ct)
    {
        if (request.BookingId is not { } bookingId) return PaymentErrors.BookingRequired;

        var charge = await bookings.GetChargeAsync(bookingId, payerUserId, ct);
        if (!charge.IsSuccess) return charge.Error;

        var court = (await clubs.GetCourtSummariesAsync([charge.Value.CourtId], ct)).SingleOrDefault();
        if (court is null) return PaymentErrors.ClubNotFound;

        var route = await routing.RouteForClubAsync(court.ClubId, ct);
        if (!route.IsSuccess) return route.Error;

        var amount = charge.Value.Amount;
        var now = clock.GetUtcNow().UtcDateTime;
        var payment = new Payment
        {
            BookingId = charge.Value.ParticipantId is null ? bookingId : null,
            ParticipantId = charge.Value.ParticipantId,
            PayerUserId = payerUserId,
            ClubId = court.ClubId,
            Amount = amount,
            PlatformFee = Math.Round(amount * route.Value.FeePercent / 100m, 2, MidpointRounding.AwayFromZero),
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);

        var settings = mercadoPagoOptions.Value;
        var startsAt = CordobaTime.ToLocal(charge.Value.StartsAtUtc);
        var title = $"{court.ClubName} · {court.CourtName} · {startsAt.ToString("ddd d/M HH:mm", SpanishArgentina)}"
                    + (charge.Value.ParticipantId is null ? string.Empty : " (tu parte)");
        var payBefore = CordobaTime.ToLocal(charge.Value.PayBeforeUtc);

        MpPreference preference;
        try
        {
            preference = await mercadoPago.CreatePreferenceAsync(
                route.Value.AccessToken,
                new MpPreferenceRequest(
                    ExternalReference: payment.Id.ToString(),
                    Title: title,
                    UnitPrice: amount,
                    MarketplaceFee: route.Value.FeeDeductedByMercadoPago ? payment.PlatformFee : null,
                    ExpiresAt: payBefore,
                    NotificationUrl: settings.ResolveNotificationUrl(Endpoints.PaymentEndpoints.WebhookRoute),
                    SuccessUrl: ReturnUrl(settings, bookingId, payment.Id, "ok"),
                    FailureUrl: ReturnUrl(settings, bookingId, payment.Id, "error"),
                    PendingUrl: ReturnUrl(settings, bookingId, payment.Id, "pendiente")),
                idempotencyKey: payment.Id.ToString(),
                ct);
        }
        catch (MercadoPagoException ex)
        {
            logger.LogError(ex, "Could not create the Mercado Pago preference for payment {PaymentId}", payment.Id);
            db.Payments.Remove(payment);
            await db.SaveChangesAsync(ct);
            return PaymentErrors.MercadoPagoUnavailable;
        }

        payment.MpPreferenceId = preference.Id;
        payment.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        // Every outcome brings the player back to the result screen: Mercado Pago adds payment_id and status itself.
        var checkoutUrl = settings.UseSandbox ? preference.SandboxInitPoint : preference.InitPoint;
        return new CheckoutResponse(payment.Id, checkoutUrl, amount, payBefore);
    }

    /// <summary>The result screen. "resultado" says which back_url Mercado Pago used (ok / error / pendiente).</summary>
    private static string ReturnUrl(MercadoPagoOptions settings, Guid bookingId, Guid paymentId, string result)
        => $"{settings.ResolvePlayerReturnUrl()}?bookingId={bookingId}&paymentId={paymentId}&resultado={result}";
}

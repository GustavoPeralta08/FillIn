using FillIn.Shared.Results;

namespace FillIn.Modules.Payments.Application;

internal static class PaymentErrors
{
    public static readonly Error BookingRequired = Error.Validation("booking_required", "Indicá qué reserva querés pagar.");

    public static readonly Error ClubNotFound = Error.NotFound("club_not_found", "No encontramos el club.");

    public static readonly Error NotYourClub =
        Error.Forbidden("not_your_club", "No tenés permiso para administrar este club.");

    public static readonly Error ClubNotConnected =
        Error.Conflict("club_not_connected", "El club todavía no conectó Mercado Pago, así que no puede cobrar online.");

    public static readonly Error CollectorNotConfigured =
        new("collector_not_configured", "Los pagos online todavía no están configurados. Probá de nuevo más tarde.", 503);

    public static readonly Error InvalidOAuthState =
        Error.Validation("invalid_oauth_state", "El enlace para conectar Mercado Pago venció o no es válido. Probá de nuevo.");

    public static readonly Error MercadoPagoUnavailable =
        new("mercado_pago_unavailable", "No pudimos conectar con Mercado Pago. Probá de nuevo en unos minutos.", 502);
}

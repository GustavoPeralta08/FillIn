using FillIn.Modules.Bookings.Domain;
using FillIn.Shared.Contracts;
using FillIn.Shared.Time;

namespace FillIn.Modules.Bookings.Application;

/// <summary>The texts of the booking notifications (Spanish, Argentina) and where they lead.</summary>
internal static class BookingNotices
{
    private static readonly string[] Weekdays = ["domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado"];

    public static UserNotification Confirmed(Booking b, Guid userId, string club, DateTime nowUtc) => new(
        userId,
        NotificationKind.BookingConfirmed,
        "¡Reserva confirmada!",
        $"Tu turno en {club} es {When(b.StartsAt, nowUtc)}.",
        UrlOf(b),
        $"confirmed:{b.Id}");

    public static UserNotification MatchComplete(Booking b, Guid userId, string club, DateTime nowUtc) => new(
        userId,
        NotificationKind.MatchComplete,
        "¡Partido completo!",
        $"Ya están los {b.TotalSlots} jugadores para {When(b.StartsAt, nowUtc)} en {club}.",
        UrlOf(b),
        $"match-complete:{b.Id}:{userId}");

    public static UserNotification HoldEnding(Booking b, Guid userId, string club, DateTime nowUtc) => new(
        userId,
        NotificationKind.PaymentPending,
        "Tu turno está por liberarse",
        $"Pagá antes de las {Time(b.HoldExpiresAt ?? nowUtc)} para quedarte con {When(b.StartsAt, nowUtc)} en {club}.",
        UrlOf(b),
        $"hold-ending:{b.Id}");

    public static UserNotification PaymentDue(Booking b, Participant p, string club, DateTime nowUtc, DateTime? payBeforeUtc) => new(
        p.UserId,
        NotificationKind.PaymentPending,
        "Te falta pagar tu parte",
        (b.PaymentMode == PaymentMode.Alias
            ? $"Transferile {Ars(p.Amount)} a quien organizó"
            : $"Pagá {Ars(p.Amount)} con Mercado Pago")
        + (payBeforeUtc is { } before ? $" antes de las {Time(before)}" : "")
        + $" para {When(b.StartsAt, nowUtc)} en {club}.",
        UrlOf(b),
        $"payment-due:{p.Id}");

    /// <param name="refunded">What this player gets back (0 when they paid nothing or the club keeps it).</param>
    public static UserNotification Cancelled(Booking b, Guid userId, string club, DateTime nowUtc, decimal refunded) => new(
        userId,
        NotificationKind.BookingCancelled,
        b.IsOpenMatch ? "Se canceló el partido" : "Se canceló la reserva",
        $"Quien organizó canceló el turno de {When(b.StartsAt, nowUtc)} en {club}."
        + (refunded > 0 ? $" Te devolvemos {Ars(refunded)} por Mercado Pago." : ""),
        UrlOf(b),
        $"cancelled:{b.Id}:{userId}");

    public static UserNotification Refunded(Booking b, Guid userId, string club, DateTime nowUtc, decimal amount) => new(
        userId,
        NotificationKind.PaymentRefunded,
        "Te devolvieron un pago",
        $"Mercado Pago te devolvió {Ars(amount)} de tu turno de {When(b.StartsAt, nowUtc)} en {club}.",
        UrlOf(b),
        $"refunded:{b.Id}:{userId}:{Ars(amount)}");

    public static UserNotification Reminder(Booking b, Guid userId, string club, string address, DateTime nowUtc) => new(
        userId,
        NotificationKind.Reminder,
        $"Jugás {When(b.StartsAt, nowUtc)}",
        $"{club}, {address}. ¡Llegá unos minutos antes!",
        UrlOf(b),
        $"reminder:{b.Id}:{userId}");

    public static string UrlOf(Booking b) => b.IsOpenMatch ? $"/partidos/{b.Id}" : $"/pago?bookingId={b.Id}";

    /// <summary>"hoy a las 19:30", "mañana a las 19:30" or "el jueves 10/12 a las 19:30" (Córdoba time).</summary>
    internal static string When(DateTime startsAtUtc, DateTime nowUtc)
    {
        var start = CordobaTime.ToLocal(startsAtUtc);
        var today = DateOnly.FromDateTime(CordobaTime.ToLocal(nowUtc).DateTime);
        var day = DateOnly.FromDateTime(start.DateTime);
        var prefix = day == today ? "hoy"
            : day == today.AddDays(1) ? "mañana"
            : $"el {Weekdays[(int)day.DayOfWeek]} {day.Day}/{day.Month}";
        return $"{prefix} a las {start:HH\\:mm}";
    }

    private static string Time(DateTime utc) => CordobaTime.ToLocal(utc).ToString("HH\\:mm");

    /// <summary>"$ 7.500" (Argentine thousands separator, cents only when there are).</summary>
    internal static string Ars(decimal amount)
    {
        var format = amount % 1 == 0 ? "#,0" : "#,0.00";
        var text = amount.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
        return "$ " + text.Replace(",", "#").Replace(".", ",").Replace("#", ".");
    }
}

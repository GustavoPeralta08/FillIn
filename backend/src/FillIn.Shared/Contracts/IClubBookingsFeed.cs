namespace FillIn.Shared.Contracts;

/// <summary>
/// Implemented by the Bookings module: the bookings of some courts, for the club's calendar feed (ICS),
/// which the Clubs module renders without reading the bookings schema.
/// </summary>
public interface IClubBookingsFeed
{
    /// <summary>Held or confirmed bookings of these courts that overlap [fromUtc, toUtc), by start.</summary>
    Task<IReadOnlyList<FeedBooking>> GetBookingsAsync(
        IReadOnlyCollection<Guid> courtIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);
}

/// <param name="Summary">Short Spanish text for the event, without the court ("Reserva · pagada").</param>
public sealed record FeedBooking(Guid Id, Guid CourtId, DateTime StartsAtUtc, DateTime EndsAtUtc, string Summary);

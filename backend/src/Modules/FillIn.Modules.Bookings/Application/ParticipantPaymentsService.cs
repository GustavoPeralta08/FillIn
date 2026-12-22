using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Application;

/// <summary>
/// Alias mode: the organizer paid the court and the others transfer their share outside the app.
/// A player says "I transferred" (claims_paid) and the organizer confirms it (paid).
/// </summary>
internal sealed class ParticipantPaymentsService(BookingsDbContext db)
{
    /// <summary>Visible to the organizer and to the booking's participants.</summary>
    public async Task<Result<IReadOnlyList<ParticipantResponse>>> ListAsync(Guid bookingId, Guid userId, CancellationToken ct)
    {
        var booking = await db.Bookings.AsNoTracking().Include(b => b.Participants)
            .SingleOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null) return BookingErrors.BookingNotFound;
        if (booking.Participants.All(p => p.UserId != userId)) return BookingErrors.NotAParticipant;

        return booking.Participants
            .OrderByDescending(p => p.UserId == booking.OrganizerId)
            .Select(p => ToResponse(p, booking))
            .ToList();
    }

    public async Task<Result<ParticipantResponse>> ClaimPaidAsync(Guid bookingId, Guid userId, CancellationToken ct)
    {
        var booking = await db.Bookings.Include(b => b.Participants).SingleOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null) return BookingErrors.BookingNotFound;
        if (booking.PaymentMode != PaymentMode.Alias) return BookingErrors.NotAnAliasBooking;

        var participant = booking.Participants.SingleOrDefault(p => p.UserId == userId && p.UserId != booking.OrganizerId);
        if (participant is null) return BookingErrors.NotAParticipant;

        if (participant.PaymentStatus == ParticipantPaymentStatus.Pending)
        {
            participant.PaymentStatus = ParticipantPaymentStatus.ClaimsPaid;
            await db.SaveChangesAsync(ct);
        }

        return ToResponse(participant, booking);
    }

    public async Task<Result<ParticipantResponse>> ConfirmPaidAsync(
        Guid bookingId, Guid organizerId, Guid participantUserId, CancellationToken ct)
    {
        var booking = await db.Bookings.Include(b => b.Participants).SingleOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null) return BookingErrors.BookingNotFound;
        if (booking.OrganizerId != organizerId) return BookingErrors.OnlyOrganizerConfirms;
        if (booking.PaymentMode != PaymentMode.Alias) return BookingErrors.NotAnAliasBooking;

        var participant = booking.Participants.SingleOrDefault(p => p.UserId == participantUserId && p.UserId != organizerId);
        if (participant is null) return BookingErrors.NotAParticipant;

        if (participant.PaymentStatus != ParticipantPaymentStatus.Paid)
        {
            participant.PaymentStatus = ParticipantPaymentStatus.Paid;
            await db.SaveChangesAsync(ct);
        }

        return ToResponse(participant, booking);
    }

    private static ParticipantResponse ToResponse(Participant p, Booking booking)
        => new(p.UserId, p.UserId == booking.OrganizerId, p.Amount, p.PaymentStatus);
}

namespace FillIn.Modules.Bookings.Domain;

public class Participant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid BookingId { get; set; }

    /// <summary>User from the Identity module. No foreign key.</summary>
    public Guid UserId { get; set; }

    /// <summary>This participant's share, in ARS.</summary>
    public decimal Amount { get; set; }

    public ParticipantPaymentStatus PaymentStatus { get; set; } = ParticipantPaymentStatus.Pending;

    public Booking? Booking { get; set; }
}

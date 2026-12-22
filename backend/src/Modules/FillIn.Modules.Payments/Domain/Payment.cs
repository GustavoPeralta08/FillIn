namespace FillIn.Modules.Payments.Domain;

/// <summary>
/// One Mercado Pago checkout for a booking (full and alias modes: the whole court) or for one
/// participant's share (split mode): exactly one of BookingId / ParticipantId is set.
/// No card data is ever stored: the player pays on Mercado Pago's own checkout page.
/// </summary>
public class Payment
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Booking from the Bookings module. No foreign key: modules don't share tables.</summary>
    public Guid? BookingId { get; set; }

    /// <summary>Participant from the Bookings module. No foreign key.</summary>
    public Guid? ParticipantId { get; set; }

    /// <summary>The user who pays (Identity module).</summary>
    public Guid PayerUserId { get; set; }

    /// <summary>The club that receives the money (Clubs module).</summary>
    public Guid ClubId { get; set; }

    /// <summary>Total charged to the player, in ARS.</summary>
    public decimal Amount { get; set; }

    /// <summary>FillIn's commission (marketplace_fee), in ARS, included in <see cref="Amount"/>.</summary>
    public decimal PlatformFee { get; set; }

    /// <summary>Mercado Pago checkout preference created for this payment.</summary>
    public string? MpPreferenceId { get; set; }

    /// <summary>Mercado Pago payment id. Null until the player pays.</summary>
    public string? MpPaymentId { get; set; }

    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>PostgreSQL xmin, optimistic concurrency.</summary>
    public uint Version { get; set; }
}

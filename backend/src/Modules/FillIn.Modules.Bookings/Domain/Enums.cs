namespace FillIn.Modules.Bookings.Domain;

public enum BookingStatus
{
    /// <summary>Court reserved for a few minutes while payment completes. Blocks the slot.</summary>
    Held,
    Confirmed,
    /// <summary>Cancelled or expired hold. The only status that frees the slot.</summary>
    Cancelled,
}

public enum PaymentMode
{
    /// <summary>The organizer pays the whole court through Mercado Pago.</summary>
    Full,
    /// <summary>Each participant pays their share through Mercado Pago.</summary>
    Split,
    /// <summary>Participants transfer their share to the organizer's payment alias.</summary>
    Alias,
    /// <summary>Paid at the club, outside FillIn. Used for manual bookings.</summary>
    Offline,
}

public enum BookingSource
{
    /// <summary>Booked by a player in the app.</summary>
    App,
    /// <summary>Entered by the club (e.g. a booking taken by phone).</summary>
    Manual,
    /// <summary>
    /// The club took the court out of booking (maintenance, an event…). A booking row with no participants,
    /// so the same no-overlap constraint keeps blocks and real bookings apart.
    /// </summary>
    Block,
}

/// <summary>Why a court is blocked. Only set on <see cref="BookingSource.Block"/> rows.</summary>
public enum BlockReason { Maintenance, Event, ManualBooking }

public enum ParticipantPaymentStatus
{
    Pending,
    /// <summary>Participant says they transferred to the alias; the organizer hasn't confirmed yet.</summary>
    ClaimsPaid,
    Paid,
    /// <summary>They had paid through Mercado Pago and got it back (the booking or match was cancelled or released).</summary>
    Refunded,
}

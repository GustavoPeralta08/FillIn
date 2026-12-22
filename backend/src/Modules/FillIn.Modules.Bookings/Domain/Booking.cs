using FillIn.Shared;
using NpgsqlTypes;

namespace FillIn.Modules.Bookings.Domain;

/// <summary>
/// A court reservation. When <see cref="IsOpenMatch"/> is true, other players can join
/// it until <see cref="FreeSlots"/> reaches zero. All times are UTC.
/// </summary>
public class Booking
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Court from the Clubs module. No foreign key: modules don't share tables.</summary>
    public Guid CourtId { get; set; }

    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }

    /// <summary>
    /// [StartsAt, EndsAt) as a tstzrange, computed by PostgreSQL. Read-only. Used by the
    /// no-overlap exclusion constraint and by availability queries.
    /// </summary>
    public NpgsqlRange<DateTime> Period { get; private set; }

    public BookingStatus Status { get; set; } = BookingStatus.Held;
    public BookingSource Source { get; set; } = BookingSource.App;

    /// <summary>Price of the court for this booking, in ARS, fixed when it was created.</summary>
    public decimal Price { get; set; }

    /// <summary>Who the club booked for, for manual bookings ("Juan, 351 555-1234"). Null for app bookings.</summary>
    public string? CustomerName { get; set; }

    public PaymentMode PaymentMode { get; set; }
    public bool IsOpenMatch { get; set; }

    /// <summary>Why the club blocked the court. Set exactly when <see cref="Source"/> is Block.</summary>
    public BlockReason? BlockReason { get; set; }

    /// <summary>Required level for an open padel match; null means any level.</summary>
    public PadelCategory? Category { get; set; }

    /// <summary>
    /// Players the booking is for. Open matches: the match size. Regular bookings: how many split the
    /// cost (split and alias), between 2 and the court's capacity; the organizer can change it while
    /// nothing has been paid.
    /// </summary>
    public short TotalSlots { get; set; }
    public short FreeSlots { get; set; }

    /// <summary>
    /// User from the Identity module (no foreign key): the player who booked, or the
    /// club_admin who entered a manual booking.
    /// </summary>
    public Guid OrganizerId { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Secret code of the link the organizer shares so others join a regular booking (split or alias).
    /// Null until the organizer picks one of those modes.
    /// </summary>
    public string? InviteCode { get; set; }

    /// <summary>
    /// Regular split bookings: when the organizer paid whatever the others hadn't (after the split
    /// deadline), or paid the whole court. From then on nobody else pays through the app.
    /// </summary>
    public DateTime? RemainderPaidAt { get; set; }

    /// <summary>
    /// Percentage of every amount charged through Mercado Pago (the club's deposit when the booking was
    /// made, 100 when it had none). The rest is paid at the club. Fixed at creation: a later change of
    /// the club's settings doesn't change a booking already made.
    /// </summary>
    public decimal DepositPercentage { get; set; } = 100m;

    /// <summary>The club's cancellation notice, in hours, when the booking was made (also fixed).</summary>
    public int CancellationNoticeHours { get; set; }

    /// <summary>When the booking or match was cancelled by its organizer. Null otherwise.</summary>
    public DateTime? CancelledAt { get; set; }

    /// <summary>
    /// Offline (manual) bookings: when the club marked the court as collected at the club. Null while
    /// still to collect. App bookings are paid through Mercado Pago instead.
    /// </summary>
    public DateTime? PaidAtClubAt { get; set; }

    /// <summary>When a Held booking stops blocking the court. Required while Held.</summary>
    public DateTime? HoldExpiresAt { get; set; }

    /// <summary>
    /// Open matches: until when players can join or leave through the app. The match is never released when
    /// it doesn't fill: it stays booked and is played at its time (spots can be filled outside the app).
    /// </summary>
    public DateTime? JoinClosesAt { get; set; }

    /// <summary>Optimistic concurrency token (PostgreSQL xmin), e.g. two players taking the last slot.</summary>
    public uint Version { get; set; }

    public List<Participant> Participants { get; set; } = [];
}

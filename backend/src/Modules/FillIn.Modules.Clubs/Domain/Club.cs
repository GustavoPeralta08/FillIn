namespace FillIn.Modules.Clubs.Domain;

public class Club
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>The club_admin who created and manages the club (user from Identity, no FK).</summary>
    public Guid OwnerUserId { get; set; }

    public required string Name { get; set; }
    public required string Address { get; set; }

    /// <summary>Neighborhood or zone of Córdoba (e.g. "Nueva Córdoba", "Cerro de las Rosas").</summary>
    public required string Area { get; set; }

    /// <summary>Starts Pending; only a platform_admin can set it to Verified or Rejected.</summary>
    public ClubStatus Status { get; set; } = ClubStatus.Pending;

    /// <summary>Why the last review rejected it, shown to the owner. Kept after a resubmission for the record.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>When a platform_admin last approved or rejected it.</summary>
    public DateTime? ReviewedAt { get; set; }

    /// <summary>True once the club completed Mercado Pago OAuth and can receive split payments.</summary>
    public bool MpAccountConnected { get; set; }

    /// <summary>Deposit required to confirm a booking, as a percentage of the price (0–100).</summary>
    public decimal DepositPercentage { get; set; }

    /// <summary>
    /// True: reserving a court needs an online deposit/payment to confirm (held 10 minutes, confirmed when paid).
    /// False: the booking is confirmed at once and settled at the club.
    /// </summary>
    public bool RequiresOnlinePayment { get; set; } = true;

    /// <summary>Minimum notice, in hours, to cancel a booking with a refund.</summary>
    public int CancellationNoticeHours { get; set; }

    /// <summary>SHA-256 of the secret in the read-only ICS link. Null when there is no link.</summary>
    public string? CalendarFeedTokenHash { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Soft delete: archived clubs are hidden and read-only (bookings may still reference them).</summary>
    public DateTime? ArchivedAt { get; set; }

    public List<Court> Courts { get; set; } = [];
    public List<ExternalCalendar> ExternalCalendars { get; set; } = [];
}

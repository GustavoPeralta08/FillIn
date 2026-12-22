using FillIn.Shared;
namespace FillIn.Modules.Clubs.Domain;

public class Court
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ClubId { get; set; }

    /// <summary>Shown to players and on the club panel, e.g. "Cancha 1". Unique within the club.</summary>
    public required string Name { get; set; }

    public Sport Sport { get; set; }

    /// <summary>Required for football, always null for padel (enforced by a CHECK constraint).</summary>
    public FootballFormat? Format { get; set; }

    public bool Indoor { get; set; }

    /// <summary>Soft delete: bookings (another module) reference courts, so they are never hard-deleted.</summary>
    public DateTime? ArchivedAt { get; set; }

    public Club? Club { get; set; }
    public List<PriceSlot> PriceSlots { get; set; } = [];

    /// <summary>Photos, in display order (see <see cref="CourtImage.Position"/>).</summary>
    public List<CourtImage> Images { get; set; } = [];
}

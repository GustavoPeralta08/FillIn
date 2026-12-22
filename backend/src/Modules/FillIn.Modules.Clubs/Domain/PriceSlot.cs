namespace FillIn.Modules.Clubs.Domain;

/// <summary>
/// One bookable turn of a court, repeated every week, in local Córdoba time.
/// EndTime 00:00 means "until midnight"; windows after midnight belong to the next weekday.
/// </summary>
public class PriceSlot
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid CourtId { get; set; }
    public DayOfWeek Weekday { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }

    /// <summary>Price in ARS for the whole slot.</summary>
    public decimal Price { get; set; }

    public Court? Court { get; set; }
}

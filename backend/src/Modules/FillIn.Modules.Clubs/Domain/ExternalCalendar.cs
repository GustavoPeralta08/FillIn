namespace FillIn.Modules.Clubs.Domain;

public class ExternalCalendar
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ClubId { get; set; }
    public ExternalCalendarType Type { get; set; }

    /// <summary>
    /// ICS feed URL or Google connection token. This is a secret: it must be encrypted
    /// before it is written here (pending, to be done with the calendar sync step).
    /// </summary>
    public required string Connection { get; set; }

    public Club? Club { get; set; }
}

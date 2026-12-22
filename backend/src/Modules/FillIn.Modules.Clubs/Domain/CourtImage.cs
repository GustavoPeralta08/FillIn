namespace FillIn.Modules.Clubs.Domain;

/// <summary>A photo of a court. The file lives in file storage under <see cref="StorageKey"/>.</summary>
public class CourtImage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid CourtId { get; set; }

    /// <summary>Server-chosen key, e.g. "courts/{courtId}/{id}.jpg". Never built from the client's file name.</summary>
    public required string StorageKey { get; set; }

    public required string ContentType { get; set; }
    public int SizeBytes { get; set; }

    /// <summary>Display order; the lowest is the cover photo.</summary>
    public int Position { get; set; }

    public DateTime CreatedAt { get; set; }

    public Court? Court { get; set; }
}

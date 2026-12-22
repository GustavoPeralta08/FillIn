namespace FillIn.Shared.Storage;

/// <summary>
/// Where uploaded files (court photos, later avatars…) live. Modules only know this interface, so moving
/// from a local folder to object storage + CDN is a registration change, not a code change.
/// Keys are chosen by the server (never by the client), e.g. "courts/{courtId}/{imageId}.jpg".
/// </summary>
public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default);

    /// <summary>Deleting a file that doesn't exist is not an error.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>The URL players' devices load the file from (a CDN address in production).</summary>
    string GetPublicUrl(string key);
}

namespace FillIn.Shared.Storage;

public sealed class FileStorageOptions
{
    public const string Section = "Storage";

    /// <summary>
    /// "Local": files in <see cref="LocalPath"/>, served by this API under /media (development, single server).
    /// Anything else means "I register my own <see cref="IFileStorage"/>" (object storage adapter), see
    /// <see cref="FileStorageExtensions.AddFileStorage"/>.
    /// </summary>
    public string Provider { get; set; } = "Local";

    /// <summary>Local provider: folder for the files. Relative paths start at the app's content root.</summary>
    public string LocalPath { get; set; } = "uploads";

    /// <summary>
    /// Start of every public file URL. "/media" serves from this API. In production point it at the CDN,
    /// e.g. "https://cdn.fillin.app/media".
    /// </summary>
    public string PublicBaseUrl { get; set; } = "/media";
}

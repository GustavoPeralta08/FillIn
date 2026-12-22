using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace FillIn.Shared.Storage;

/// <summary>Development storage: files in a local folder, served by the API under /media.</summary>
internal sealed class LocalFileStorage : IFileStorage
{
    public const string RequestPath = "/media";

    private readonly string _root;
    private readonly string _publicBaseUrl;

    public LocalFileStorage(IOptions<FileStorageOptions> options, IWebHostEnvironment environment)
    {
        _root = Path.GetFullPath(options.Value.LocalPath, environment.ContentRootPath);
        _publicBaseUrl = options.Value.PublicBaseUrl.TrimEnd('/');
        Directory.CreateDirectory(_root);
    }

    public string Root => _root;

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        await content.CopyToAsync(file, cancellationToken);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        File.Delete(Resolve(key));
        return Task.CompletedTask;
    }

    public string GetPublicUrl(string key) => $"{_publicBaseUrl}/{key}";

    /// <summary>The full path of a key, refusing anything that would leave the storage folder.</summary>
    private string Resolve(string key)
    {
        var path = Path.GetFullPath(Path.Combine(_root, key));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid storage key.", nameof(key));
        }

        return path;
    }
}

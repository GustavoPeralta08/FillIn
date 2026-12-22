using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace FillIn.Shared.Storage;

public static class FileStorageExtensions
{
    /// <summary>
    /// Registers <see cref="IFileStorage"/> from the "Storage" section. Provider "Local" (default) stores in a
    /// folder. For object storage, register your own <see cref="IFileStorage"/> (S3, GCS, Azure Blob…) BEFORE
    /// calling this and set Storage:Provider to its name: no cloud adapter ships with the app yet.
    /// </summary>
    public static IServiceCollection AddFileStorage(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FileStorageOptions>().BindConfiguration(FileStorageOptions.Section);
        var options = configuration.GetSection(FileStorageOptions.Section).Get<FileStorageOptions>() ?? new FileStorageOptions();

        if (string.Equals(options.Provider, "Local", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<LocalFileStorage>();
            services.AddSingleton<IFileStorage>(sp => sp.GetRequiredService<LocalFileStorage>());
        }
        else if (!services.Any(s => s.ServiceType == typeof(IFileStorage)))
        {
            throw new InvalidOperationException(
                $"Storage:Provider is '{options.Provider}' but no IFileStorage is registered. " +
                "No object-storage adapter is included: implement IFileStorage and register it before AddFileStorage.");
        }

        return services;
    }

    /// <summary>Serves the local storage folder under /media (does nothing for another provider).</summary>
    public static IApplicationBuilder UseFileStorage(this IApplicationBuilder app)
    {
        if (app.ApplicationServices.GetService<LocalFileStorage>() is not { } local)
        {
            return app;
        }

        return app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(local.Root),
            RequestPath = LocalFileStorage.RequestPath,
            // Uploaded files are data, never code: no sniffing, no guessing of types.
            ServeUnknownFileTypes = false,
            OnPrepareResponse = context =>
            {
                context.Context.Response.Headers.XContentTypeOptions = "nosniff";
                context.Context.Response.Headers.CacheControl = "public, max-age=86400";
            },
        });
    }
}

using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FillIn.Shared.Security;

/// <summary>"DataProtection" section. Nothing here is secret except the certificate password.</summary>
public sealed class DataProtectionSettings
{
    public const string Section = "DataProtection";

    /// <summary>Isolates this app's keys. Must never change, or every protected value becomes unreadable.</summary>
    public string ApplicationName { get; set; } = "FillIn";

    /// <summary>
    /// "FileSystem" (default): the key ring lives in <see cref="KeysPath"/>. "Custom": the host configures the key
    /// store itself (e.g. a key vault) through the callback of <see cref="DataProtectionExtensions.AddFillInDataProtection"/>.
    /// </summary>
    public string Provider { get; set; } = "FileSystem";

    /// <summary>Dev: a mounted/Docker-volume folder. Prod: a folder shared by every instance. Relative to the content root.</summary>
    public string KeysPath { get; set; } = "keys";

    /// <summary>Optional PKCS#12 (.pfx) that encrypts the keys at rest. Strongly recommended outside development.</summary>
    public string? CertificatePath { get; set; }

    /// <summary>Secret: user-secrets in dev, environment variable / key vault in production.</summary>
    public string? CertificatePassword { get; set; }
}

public static class DataProtectionExtensions
{
    /// <summary>
    /// Data Protection with a PERSISTED key ring, so password-reset tokens, 2FA challenges, Mercado Pago OAuth state and
    /// the encrypted seller tokens survive an API restart (and work across several instances sharing the folder).
    /// For a key vault, set DataProtection:Provider to "Custom" and configure the builder in <paramref name="custom"/>
    /// (e.g. with the Azure Key Vault or AWS KMS packages: none is included yet).
    /// </summary>
    public static IDataProtectionBuilder AddFillInDataProtection(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment,
        Action<IDataProtectionBuilder>? custom = null)
    {
        var settings = configuration.GetSection(DataProtectionSettings.Section).Get<DataProtectionSettings>() ?? new DataProtectionSettings();
        var builder = services.AddDataProtection().SetApplicationName(settings.ApplicationName);

        if (string.Equals(settings.Provider, "Custom", StringComparison.OrdinalIgnoreCase))
        {
            if (custom is null)
            {
                throw new InvalidOperationException(
                    "DataProtection:Provider is 'Custom' but no key store was configured. " +
                    "Pass the callback to AddFillInDataProtection (e.g. PersistKeysTo… + ProtectKeysWith…).");
            }

            custom(builder);
            return builder;
        }

        if (!string.Equals(settings.Provider, "FileSystem", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unknown DataProtection:Provider '{settings.Provider}'. Use FileSystem or Custom.");
        }

        var keysPath = Path.GetFullPath(settings.KeysPath, environment.ContentRootPath);
        Directory.CreateDirectory(keysPath);
        builder.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

        if (!string.IsNullOrWhiteSpace(settings.CertificatePath))
        {
            var certificate = X509CertificateLoader.LoadPkcs12FromFile(
                Path.GetFullPath(settings.CertificatePath, environment.ContentRootPath), settings.CertificatePassword);
            builder.ProtectKeysWithCertificate(certificate);
        }

        return builder;
    }
}

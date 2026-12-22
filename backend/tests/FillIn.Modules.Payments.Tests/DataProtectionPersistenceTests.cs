using FillIn.Modules.Payments.Application;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;

namespace FillIn.Modules.Payments.Tests;

/// <summary>An "API restart" is a brand new service provider over the same key folder.</summary>
public sealed class DataProtectionPersistenceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"fillin-dp-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Seller_tokens_encrypted_before_a_restart_can_be_read_after_it()
    {
        var protectedToken = Boot("keys").GetRequiredService<SellerTokens>().Protect("APP_USR-secret-seller-token");

        var afterRestart = Boot("keys").GetRequiredService<SellerTokens>();

        Assert.Equal("APP_USR-secret-seller-token", afterRestart.Unprotect(protectedToken));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(_root, "keys"), "key-*.xml"));    // the ring is on disk
    }

    [Fact]
    public void Time_limited_values_like_reset_links_survive_a_restart_too()
    {
        var first = Boot("keys").GetRequiredService<IDataProtectionProvider>().CreateProtector("reset").ToTimeLimitedDataProtector();
        var link = first.Protect("user-42", TimeSpan.FromHours(1));

        var second = Boot("keys").GetRequiredService<IDataProtectionProvider>().CreateProtector("reset").ToTimeLimitedDataProtector();

        Assert.Equal("user-42", second.Unprotect(link));
    }

    [Fact]
    public void A_different_key_folder_cannot_read_them_which_is_the_failure_this_prevents()
    {
        var protectedToken = Boot("keys-a").GetRequiredService<SellerTokens>().Protect("APP_USR-secret-seller-token");

        var other = Boot("keys-b").GetRequiredService<SellerTokens>();

        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => other.Unprotect(protectedToken));
    }

    [Fact]
    public void The_custom_provider_requires_the_host_to_bring_its_own_key_store()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:Provider"] = "Custom" }).Build();

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddFillInDataProtection(config, Environment("keys")));
    }

    private ServiceProvider Boot(string folder)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:KeysPath"] = folder })
            .Build();
        var services = new ServiceCollection();
        services.AddFillInDataProtection(config, Environment(folder));
        services.AddScoped<SellerTokens>();
        return services.BuildServiceProvider(validateScopes: false);
    }

    private IHostEnvironment Environment(string folder) => new TestEnvironment(_root);

    private sealed class TestEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

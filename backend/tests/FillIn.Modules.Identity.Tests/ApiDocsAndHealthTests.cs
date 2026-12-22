using System.Net;
using System.Text.Json;
using FillIn.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FillIn.Modules.Identity.Tests;

[Collection(ApiCollection.Name)]
public sealed class ApiDocsAndHealthTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Health_answers_OK_without_signing_in()
    {
        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("OK", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Readiness_checks_the_database_without_signing_in()
    {
        var response = await factory.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/swagger")]
    [InlineData("/swagger/index.html")]
    [InlineData("/swagger/v1/swagger.json")]
    public async Task Outside_development_swagger_is_not_served(string path)
    {
        using var production = factory.WithWebHostBuilder(b => b.UseEnvironment("Production"));

        var response = await production.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task In_development_swagger_lists_every_module_and_the_bearer_scheme_and_root_redirects_to_it()
    {
        using var development = factory.WithWebHostBuilder(b => b.UseEnvironment("Development"));
        var client = development.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var root = await client.GetAsync("/");
        var ui = await client.GetAsync("/swagger/index.html");
        using var doc = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json"));

        Assert.Equal("/swagger", root.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, ui.StatusCode);
        var paths = doc.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToList();
        Assert.Contains("/api/auth/login", paths);
        Assert.Contains(paths, p => p.StartsWith("/api/clubs"));
        Assert.Contains(paths, p => p.StartsWith("/api/bookings"));
        Assert.Contains("/api/payments/checkout", paths);
        Assert.Contains("/health", paths);
        var bearer = doc.RootElement.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        Assert.True(doc.RootElement.TryGetProperty("security", out _));                    // Authorize applies to every call
    }
}

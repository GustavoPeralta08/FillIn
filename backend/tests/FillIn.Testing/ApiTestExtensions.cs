using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FillIn.Modules.Identity.Contracts;

namespace FillIn.Testing;

public static class ApiTestExtensions
{
    public const string Password = "Padel2026";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    private static int _counter;

    public static string NewEmail() => $"jugador{Interlocked.Increment(ref _counter)}@test.fillin.ar";

    public static string NewPhone() => $"+549351{Interlocked.Increment(ref _counter):D7}";

    public static Task<HttpResponseMessage> RegisterAsync(
        this HttpClient client, string? email = null, string? phone = null, string? password = Password, string name = "Juan Pérez")
        => client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(name, email, phone, password), Json);

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, string identifier, string password = Password)
        => client.PostAsJsonAsync("/api/auth/login", new LoginRequest(identifier, password), Json);

    public static async Task<AuthTokensResponse> ReadTokensAsync(this HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<AuthTokensResponse>(Json))!;

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<T>(Json))!;

    /// <summary>The machine-readable "code" of a problem response.</summary>
    public static async Task<string?> ReadErrorCodeAsync(this HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    public static async Task<HttpClient> CreateAuthenticatedClientAsync(this FillInApiFactory factory, string? email = null, string? phone = null)
    {
        var client = factory.CreateClient();
        var response = await client.RegisterAsync(email, phone);
        response.EnsureSuccessStatusCode();
        var tokens = await response.ReadTokensAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return client;
    }
}

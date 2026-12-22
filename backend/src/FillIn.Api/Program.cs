using System.Text.Json;
using System.Text.Json.Serialization;
using FillIn.Api;
using FillIn.Modules.Bookings;
using FillIn.Modules.Clubs;
using FillIn.Modules.Identity;
using FillIn.Modules.Matches;
using FillIn.Modules.Notifications;
using FillIn.Modules.Payments;
using FillIn.Shared.Http;
using FillIn.Shared.Security;
using FillIn.Shared.Storage;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("FillIn")
    ?? throw new InvalidOperationException("Missing connection string 'ConnectionStrings:FillIn'.");

builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(
        new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false)));
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddFileStorage(builder.Configuration);
builder.Services.AddFillInDataProtection(builder.Configuration, builder.Environment);
builder.Services.AddFillInCors(builder.Configuration, builder.Environment);
builder.Services.AddFillInReverseProxy(builder.Configuration, builder.Environment);
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

// API docs: generated always (cheap), served only in Development (see below).
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "FillIn API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Name = "Authorization",
        Description = "Pegá el accessToken de POST /api/auth/login o /register (sin la palabra Bearer).",
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
    });
});

builder.Services
    .AddNotificationsModule(connectionString)
    .AddIdentityModule(connectionString)
    .AddClubsModule(connectionString)
    .AddBookingsModule(connectionString)
    .AddMatchesModule()
    .AddPaymentsModule(connectionString);

var app = builder.Build();

// Behind nginx/Caddy on the VPS: real client IP and scheme from X-Forwarded-*, then HTTPS only (+ HSTS).
app.UseFillInReverseProxy(app.Configuration, app.Environment);
app.UseExceptionHandler();

// Swagger only in Development: never exposed in Production.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "FillIn API v1");
        options.DocumentTitle = "FillIn API";
        options.EnablePersistAuthorization();   // keeps the pasted token across reloads
    });
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

app.UseFileStorage();
app.UseFillInCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapIdentityEndpoints();
app.MapClubsEndpoints();
app.MapBookingsEndpoints();
app.MapMatchesEndpoints();
app.MapPaymentsEndpoints();
app.MapNotificationsEndpoints();

// Liveness (container health checks, Coolify): the process answers. No database access on purpose.
app.MapGet("/health", () => Results.Text("OK")).AllowAnonymous().WithTags("Health");
// Readiness (uptime monitors): also reaches PostgreSQL. 200 "Healthy" or 503 "Unhealthy".
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") })
    .AllowAnonymous();

// One-shot: "dotnet FillIn.Api.dll migrate" applies every module's pending migrations and exits (any environment).
if (args.Contains("migrate", StringComparer.OrdinalIgnoreCase))
{
    await app.MigrateModuleDatabasesAsync();
    app.Logger.LogInformation("Database migrations applied.");
    return;
}

// Production compose sets Database__MigrateOnStartup=true: the schema is brought up to date before serving traffic.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    app.Logger.LogInformation("Applying database migrations on startup.");
    await app.MigrateModuleDatabasesAsync();
}

// DEVELOPMENT ONLY: "dotnet FillIn.Api.dll seed" loads the sample club, courts, turns and accounts, then exits.
if (args.Contains("seed", StringComparer.OrdinalIgnoreCase))
{
    if (!app.Environment.IsDevelopment())
    {
        Console.Error.WriteLine("The seed command only runs with ASPNETCORE_ENVIRONMENT=Development. Nothing was changed.");
        Environment.ExitCode = 1;
        return;
    }

    await app.MigrateModuleDatabasesAsync();
    var seeded = await FillIn.Shared.Development.DevelopmentSeeder.RunAsync(app.Services, app.Configuration["DevSeed:Password"]);
    Console.WriteLine("Datos de prueba cargados:");
    seeded.Summary.ForEach(line => Console.WriteLine("  " + line));
    return;
}

app.Run();

// Lets integration tests start the API with WebApplicationFactory<Program>.
public partial class Program;

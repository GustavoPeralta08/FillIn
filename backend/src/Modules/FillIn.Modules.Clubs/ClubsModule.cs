using FillIn.Modules.Clubs.Application;
using FillIn.Modules.Clubs.Endpoints;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Clubs;

public static class ClubsModule
{
    public static IServiceCollection AddClubsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ClubsDbContext>(options =>
            options.UseModuleDatabase(connectionString, ClubsDbContext.Schema));

        services.AddOptions<CourtImageOptions>().BindConfiguration(CourtImageOptions.Section);
        services.AddScoped<ClubAccess>();
        services.AddScoped<CourtImageService>();
        services.AddScoped<ClubService>();
        services.AddScoped<CourtService>();
        services.AddScoped<ScheduleService>();
        services.AddScoped<FillIn.Shared.Development.IDevelopmentSeedStep, Development.ClubsSeedStep>();
        services.AddScoped<CalendarFeedService>();
        services.AddScoped<ClubDirectory>();
        services.AddScoped<IClubsCatalog, ClubsCatalog>();
        services.AddScoped<IClubPaymentAccounts, ClubPaymentAccounts>();
        return services;
    }

    public static IEndpointRouteBuilder MapClubsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapClubDirectoryEndpoints();
        app.MapClubEndpoints();
        app.MapAdminClubEndpoints();
        app.MapCalendarFeedEndpoints();
        return app;
    }
}

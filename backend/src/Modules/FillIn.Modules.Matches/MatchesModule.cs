using FillIn.Modules.Matches.Application;
using FillIn.Modules.Matches.Endpoints;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Matches;

/// <summary>
/// Open matches on top of bookings. This module has no tables of its own: an open match is a
/// booking (is_open_match = true) owned by the Bookings module and reached through its contract.
/// </summary>
public static class MatchesModule
{
    public static IServiceCollection AddMatchesModule(this IServiceCollection services)
    {
        services.AddOptions<MatchOptions>().BindConfiguration(MatchOptions.Section);
        services.AddScoped<MatchService>();
        return services;
    }

    public static IEndpointRouteBuilder MapMatchesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapMatchEndpoints();
        return app;
    }
}

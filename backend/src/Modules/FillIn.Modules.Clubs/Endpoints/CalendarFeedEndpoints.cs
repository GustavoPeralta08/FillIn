using FillIn.Modules.Clubs.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FillIn.Modules.Clubs.Endpoints;

internal static class CalendarFeedEndpoints
{
    private const string Route = "/api/calendar";

    /// <summary>Public link built from the current request. Behind a proxy, enable forwarded headers.</summary>
    public static string FeedUrl(HttpRequest request, string token)
        => $"{request.Scheme}://{request.Host}{Route}/{token}.ics";

    public static void MapCalendarFeedEndpoints(this IEndpointRouteBuilder app)
    {
        // Anonymous on purpose: calendar apps can't log in. The secret token is the credential.
        app.MapGet(Route + "/{token}.ics", async (string token, CalendarFeedService service, CancellationToken ct) =>
            await service.RenderAsync(token, ct) is { } ics
                ? Results.Text(ics, "text/calendar; charset=utf-8")
                : Results.NotFound())
            .AllowAnonymous()
            .WithTags("Calendar");
    }
}

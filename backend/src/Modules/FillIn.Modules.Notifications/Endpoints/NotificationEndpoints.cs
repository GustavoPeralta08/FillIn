using FillIn.Modules.Notifications.Application;
using FillIn.Modules.Notifications.Contracts;
using FillIn.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FillIn.Modules.Notifications.Endpoints;

internal static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var center = app.MapGroup("/api/notifications").WithTags("Notifications").RequireAuthorization();

        center.MapGet("/", async (HttpContext http, NotificationCenter service, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(http.User.GetUserId(), ct)));

        center.MapGet("/unread-count", async (HttpContext http, NotificationCenter service, CancellationToken ct) =>
            Results.Ok(new UnreadCountResponse(await service.UnreadAsync(http.User.GetUserId(), ct))));

        center.MapPost("/{notificationId:guid}/read", async (Guid notificationId, HttpContext http, NotificationCenter service, CancellationToken ct) =>
            (await service.MarkReadAsync(http.User.GetUserId(), notificationId, ct)).ToHttpResult(Results.Ok));

        center.MapPost("/read-all", async (HttpContext http, NotificationCenter service, CancellationToken ct) =>
            Results.Ok(await service.MarkAllReadAsync(http.User.GetUserId(), ct)));

        var push = app.MapGroup("/api/push").WithTags("Notifications");

        push.MapGet("/config", (NotificationCenter service) => Results.Ok(service.PushConfig())).AllowAnonymous();

        push.MapPut("/subscriptions", async (PushSubscriptionRequest request, HttpContext http, NotificationCenter service, CancellationToken ct) =>
                (await service.SubscribeAsync(http.User.GetUserId(), request, ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization();

        push.MapPost("/subscriptions/remove", async (RemovePushSubscriptionRequest request, HttpContext http, NotificationCenter service, CancellationToken ct) =>
            {
                await service.UnsubscribeAsync(http.User.GetUserId(), request, ct);
                return Results.NoContent();
            })
            .RequireAuthorization();
    }
}

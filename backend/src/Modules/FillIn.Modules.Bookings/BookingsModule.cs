using FillIn.Modules.Bookings.Application;
using FillIn.Modules.Bookings.Endpoints;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Bookings;

public static class BookingsModule
{
    public static IServiceCollection AddBookingsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<BookingsDbContext>(options =>
            options.UseModuleDatabase(connectionString, BookingsDbContext.Schema));

        services.AddOptions<BookingOptions>().BindConfiguration(BookingOptions.Section);
        services.AddScoped<HoldReleaser>();
        services.AddScoped<AvailabilityService>();
        services.AddScoped<BookingService>();
        services.AddScoped<BookingCancellation>();
        services.AddScoped<BlockService>();
        services.AddScoped<IOpenMatchBookings, OpenMatchBookings>();
        services.AddScoped<IBookingPayments, BookingPayments>();
        services.AddScoped<ParticipantPaymentsService>();
        services.AddScoped<PaymentPlanService>();
        services.AddScoped<MyBookingsService>();
        services.AddScoped<ClubAgendaService>();
        services.AddScoped<IClubBookingsFeed, ClubBookingsFeed>();
        services.AddHostedService<ExpiredHoldsBackgroundService>();
        services.AddScoped<BookingReminders>();
        services.AddHostedService<BookingRemindersBackgroundService>();
        return services;
    }

    public static IEndpointRouteBuilder MapBookingsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapBookingEndpoints();
        return app;
    }
}

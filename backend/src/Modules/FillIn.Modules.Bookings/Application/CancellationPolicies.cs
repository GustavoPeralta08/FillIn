using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Shared.Time;

namespace FillIn.Modules.Bookings.Application;

/// <summary>
/// The club's cancellation rule, fixed on the booking when it was made: cancelling at least
/// <see cref="Booking.CancellationNoticeHours"/> before the turn is refunded; cancelling later keeps the deposit.
/// </summary>
internal static class CancellationPolicies
{
    /// <summary>The last moment a cancellation is refunded.</summary>
    public static DateTime RefundableUntil(Booking booking) => booking.StartsAt - TimeSpan.FromHours(booking.CancellationNoticeHours);

    public static bool IsRefundable(Booking booking, DateTime cancelledAtUtc) => cancelledAtUtc <= RefundableUntil(booking);

    public static CancellationPolicyInfo Describe(Booking booking, DateTime nowUtc)
        => new(booking.CancellationNoticeHours, CordobaTime.ToLocal(RefundableUntil(booking)), IsRefundable(booking, nowUtc));
}

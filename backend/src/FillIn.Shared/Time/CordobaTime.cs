namespace FillIn.Shared.Time;

/// <summary>
/// FillIn stores every instant in UTC. Club schedules (price slots) are local wall-clock times
/// in Córdoba, so this converts between the two.
/// </summary>
public static class CordobaTime
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Cordoba");

    public static DateTime ToUtc(DateOnly date, TimeOnly time)
        => TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time, DateTimeKind.Unspecified), Zone);

    /// <summary>The same instant with Córdoba's offset, e.g. 2026-12-20T18:00:00-03:00.</summary>
    public static DateTimeOffset ToLocal(DateTime utc)
    {
        var instant = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
        return TimeZoneInfo.ConvertTime(instant, Zone);
    }

    public static DateTimeOffset ToLocal(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Zone);

    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(ToLocal(clock.GetUtcNow()).DateTime);
}

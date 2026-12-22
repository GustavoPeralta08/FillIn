namespace FillIn.Modules.Bookings;

public sealed class BookingOptions
{
    public const string Section = "Bookings";

    /// <summary>How long a new booking holds the court while the player pays (clubs that require online payment).</summary>
    public TimeSpan HoldDuration { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Regular split bookings: the others can pay their share through the app until this long before
    /// the turn. After that, the organizer pays whatever is missing.
    /// </summary>
    public TimeSpan SplitPaymentDeadline { get; set; } = TimeSpan.FromHours(2);

    /// <summary>How often the background process releases expired holds.</summary>
    public TimeSpan HoldReleaseInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How often the reminders below are looked for.</summary>
    public TimeSpan ReminderInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>"Your turn is about to be released": this long before an unpaid hold ends.</summary>
    public TimeSpan HoldEndingNotice { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>"You still owe your share": from this long before the turn.</summary>
    public TimeSpan PaymentDueNotice { get; set; } = TimeSpan.FromHours(24);

    /// <summary>"You play soon": this long before the turn.</summary>
    public TimeSpan ReminderBeforeStart { get; set; } = TimeSpan.FromHours(2);
}

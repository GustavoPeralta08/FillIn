namespace FillIn.Shared;

/// <summary>
/// Padel playing level, from the lowest (Seventh, "7ma") to the highest offered (Second, "2da").
/// Shared because Identity (player level) and Bookings (open match category) both use it.
/// </summary>
public enum PadelCategory
{
    Seventh,
    Sixth,
    Fifth,
    Fourth,
    Third,
    Second,
}

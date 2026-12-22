namespace FillIn.Shared;

/// <summary>
/// The deposit ("seña") a club asks to confirm a booking: a percentage of what is owed, paid through
/// Mercado Pago. The rest is paid at the club. A club that never set one (0) charges the full amount.
/// </summary>
public static class Deposit
{
    /// <summary>The percentage a booking is charged: the club's deposit, or 100 when it has none.</summary>
    public static decimal EffectivePercentage(decimal clubDepositPercentage)
        => clubDepositPercentage is > 0 and < 100 ? clubDepositPercentage : 100m;

    /// <summary><paramref name="amount"/> × percentage, to the cent (half up).</summary>
    public static decimal Of(decimal percentage, decimal amount)
        => percentage >= 100m ? amount : Math.Round(amount * percentage / 100m, 2, MidpointRounding.AwayFromZero);
}

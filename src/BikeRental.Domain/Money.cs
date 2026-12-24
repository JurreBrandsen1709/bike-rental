namespace BikeRental.Domain;

/// <summary>Helpers for amounts of money, which are always <see cref="decimal"/> (ADR 0003).</summary>
public static class Money
{
    private const int DecimalsInCents = 2;

    /// <summary>Rounds an amount to cents. Use only where money leaves the system (ADR 0003).</summary>
    public static decimal RoundToCents(decimal amount) =>
        Math.Round(amount, DecimalsInCents, MidpointRounding.AwayFromZero);
}

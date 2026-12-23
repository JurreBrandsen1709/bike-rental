namespace BikeRental.Domain;

public static class Money
{
    /// <summary>Rounds an amount to cents. Use only where money leaves the system (ADR 0003).</summary>
    public static decimal RoundToCents(decimal amount) =>
        Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}

namespace BikeRental.Domain;

/// <summary>A fixed price per hour, charged per started minute.</summary>
public sealed record Tariff(decimal HourlyPrice)
{
    private const decimal MinutesPerHour = 60m;

    public static Tariff Standard { get; } = new(2.50m);

    /// <summary>Unrounded price for a rental of the given duration. Round only at the boundary (ADR 0003).</summary>
    public decimal PriceFor(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);

        var startedMinutes = (decimal)Math.Ceiling(duration.TotalMinutes);
        return HourlyPrice * startedMinutes / MinutesPerHour;
    }
}

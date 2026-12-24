namespace Measure.Acceptance;

/// <summary>
/// The expected money amounts, written straight from the spec and independent of the code under test:
/// the hourly price of 2.50 charged per started minute, and a late fee of 10.00 per started day after the first 24 hours.
/// Framework types are written with global:: (see LateFeeCriteria).
/// </summary>
public static class Oracle
{
    private const decimal HourlyPrice = 2.50m;
    private const decimal LateFeePerDay = 10.00m;
    private const int MinutesPerDay = 24 * 60;

    /// <summary>Unrounded price of a rental of whole <paramref name="minutes"/>.</summary>
    public static decimal Price(int minutes) => HourlyPrice * minutes / 60m;

    /// <summary>Unrounded late fee, or null when the rental lasted 24 hours or less.</summary>
    public static decimal? LateFee(int minutes) =>
        minutes <= MinutesPerDay ? null : (decimal)global::System.Math.Ceiling((minutes - MinutesPerDay) / (double)MinutesPerDay) * LateFeePerDay;
}

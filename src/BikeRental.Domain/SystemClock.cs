namespace BikeRental.Domain;

/// <summary>The real clock; the only place that reads the system time (ADR 0001).</summary>
public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}

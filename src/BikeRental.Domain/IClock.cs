namespace BikeRental.Domain;

/// <summary>The only source of the current time. See docs/adr/0001-clock.md.</summary>
public interface IClock
{
    /// <summary>The current time in UTC.</summary>
    DateTime UtcNow { get; }
}

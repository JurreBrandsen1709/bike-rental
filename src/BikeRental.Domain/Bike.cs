namespace BikeRental.Domain;

/// <summary>A bike with a code like B-004, docked at a station or out on a rental.</summary>
public class Bike
{
    public int Id { get; set; }
    public required string Code { get; set; }

    /// <summary>The station the bike is docked at, or null while it is out on a rental.</summary>
    public int? StationId { get; set; }
}

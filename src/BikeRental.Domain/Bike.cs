namespace BikeRental.Domain;

public class Bike
{
    public int Id { get; set; }
    public required string Code { get; set; }

    /// <summary>The station the bike is docked at, or null while it is out on a rental.</summary>
    public int? StationId { get; set; }

    public bool IsAvailable => StationId is not null;
}

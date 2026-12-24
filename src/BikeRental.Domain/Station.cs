namespace BikeRental.Domain;

/// <summary>A place where bikes are docked.</summary>
public class Station
{
    public int Id { get; set; }
    public required string Name { get; set; }
}

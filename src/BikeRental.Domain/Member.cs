namespace BikeRental.Domain;

/// <summary>A person registered to rent bikes.</summary>
public class Member
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Email { get; set; }
}

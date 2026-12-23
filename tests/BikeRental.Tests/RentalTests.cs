using BikeRental.Domain;

namespace BikeRental.Tests;

public class RentalTests
{
    private static readonly DateTime Start = new(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Returning_a_rental_sets_end_station_and_price()
    {
        var rental = new Rental(memberId: 1, bikeId: 4, startStationId: 2, start: Start);

        rental.Return(Start.AddMinutes(90), stationId: 3, Tariff.Standard);

        Assert.Equal(Start.AddMinutes(90), rental.End);
        Assert.Equal(3, rental.EndStationId);
        Assert.Equal(3.75m, rental.Price);
        Assert.Null(rental.LateFee);
        Assert.False(rental.IsOpen);
    }
}

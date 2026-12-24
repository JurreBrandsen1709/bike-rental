using BikeRental.Domain;

namespace BikeRental.Tests;

[TestClass]
public sealed class RentalTests
{
    private static readonly DateTime Start = new(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public void Return_OpenRental_SetsEndStationAndPrice()
    {
        var rental = new Rental(memberId: 1, bikeId: 4, startStationId: 2, start: Start);

        rental.Return(Start.AddMinutes(90), stationId: 3, Tariff.Standard);

        Assert.AreEqual(Start.AddMinutes(90), rental.End);
        Assert.AreEqual(3, rental.EndStationId);
        Assert.AreEqual(3.75m, rental.Price);
        Assert.IsNull(rental.LateFee);
        Assert.IsFalse(rental.IsOpen);
    }
}

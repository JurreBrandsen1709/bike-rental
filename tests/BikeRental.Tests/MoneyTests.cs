using BikeRental.Domain;

namespace BikeRental.Tests;

[TestClass]
public sealed class MoneyTests
{
    [TestMethod]
    public void RoundToCents_HalfCentAmounts_RoundsHalfAwayFromZero()
    {
        Assert.AreEqual(4.17m, Money.RoundToCents(4.165m));
        Assert.AreEqual(4.16m, Money.RoundToCents(4.1649m));
        Assert.AreEqual(4.17m, Money.RoundToCents(Tariff.Standard.PriceFor(TimeSpan.FromMinutes(100))));
    }
}

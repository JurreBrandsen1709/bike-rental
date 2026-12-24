using BikeRental.Domain;

namespace BikeRental.Tests;

[TestClass]
public sealed class TariffTests
{
    [TestMethod]
    public void PriceFor_NinetyMinutes_ChargesHourlyPriceProRata()
    {
        var price = Tariff.Standard.PriceFor(TimeSpan.FromMinutes(90));

        Assert.AreEqual(3.75m, price);
    }

    [TestMethod]
    public void PriceFor_StartedMinute_ChargesWholeMinute()
    {
        var price = Tariff.Standard.PriceFor(new TimeSpan(0, 59, 1));

        Assert.AreEqual(2.50m, price);
    }
}

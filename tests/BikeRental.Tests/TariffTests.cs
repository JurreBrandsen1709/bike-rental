using BikeRental.Domain;

namespace BikeRental.Tests;

public class TariffTests
{
    [Fact]
    public void Standard_tariff_charges_2_50_per_hour_pro_rata()
    {
        var price = Tariff.Standard.PriceFor(TimeSpan.FromMinutes(90));

        Assert.Equal(3.75m, price);
    }

    [Fact]
    public void A_started_minute_is_charged_as_a_whole_minute()
    {
        var price = Tariff.Standard.PriceFor(new TimeSpan(0, 59, 1));

        Assert.Equal(2.50m, price);
    }
}

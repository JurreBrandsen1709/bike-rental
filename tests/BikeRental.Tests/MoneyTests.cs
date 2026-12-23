using BikeRental.Domain;

namespace BikeRental.Tests;

public class MoneyTests
{
    [Fact]
    public void Rounds_to_cents_with_halves_away_from_zero()
    {
        Assert.Equal(4.17m, Money.RoundToCents(4.165m));
        Assert.Equal(4.16m, Money.RoundToCents(4.1649m));
        Assert.Equal(4.17m, Money.RoundToCents(Tariff.Standard.PriceFor(TimeSpan.FromMinutes(100))));
    }
}

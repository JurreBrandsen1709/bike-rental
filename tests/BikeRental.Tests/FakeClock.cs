using BikeRental.Domain;

namespace BikeRental.Tests;

public sealed class FakeClock(DateTime start) : IClock
{
    public DateTime UtcNow { get; private set; } = start;

    public void Advance(TimeSpan by) => UtcNow += by;
}

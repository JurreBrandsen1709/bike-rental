using BikeRental.Domain;

namespace Measure.Acceptance.F2;

/// <summary>
/// Generative checks for the acceptance criteria of F2 (late fee for long rentals), numbered as in <c>features.json</c>.
/// Case 0 of each is the example from the spec; the generated cases vary the start and the duration. Expected values come from <see cref="Oracle"/>.
/// </summary>
[TestClass]
public sealed class LateFeeCriteria
{
    private const int MinutesPerDay = 24 * 60;
    private const int MinutesPerThirtyDays = 30 * MinutesPerDay;

    private static readonly DateTime ExampleStart = new(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime EarliestStart = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly int StartRangeInMinutes = (int)(new DateTime(2030, 12, 31, 0, 0, 0, DateTimeKind.Utc) - EarliestStart).TotalMinutes;

    private sealed record LateFeeCase(DateTime Start, int Minutes)
    {
        public override string ToString() => $"{Start:yyyy-MM-dd HH:mm} UTC, {Minutes} min";
    }

    private sealed record PriceCase(int Minutes, int Seconds)
    {
        public override string ToString() => $"{Minutes} min {Seconds} s";
    }

    [TestMethod, Criterion("F2", 1)]
    public void LateFee_Exactly24Hours_IsNull()
    {
        var generated = 0;
        CheckLateFee(1, new LateFeeCase(ExampleStart, MinutesPerDay),
            rng => generated++ == 0 ? MinutesPerDay : rng.Next(1, MinutesPerDay + 1),
            input =>
            {
                var rental = ReturnedRental(input);

                Assert.IsNull(rental.LateFee);
                Assert.AreEqual(Oracle.Price(input.Minutes), rental.Price);
            });
    }

    [TestMethod, Criterion("F2", 2)]
    public void LateFee_FirstStartedMinuteOfSecondDay_IsTen()
    {
        var generated = 0;
        CheckLateFee(2, new LateFeeCase(ExampleStart, MinutesPerDay + 1),
            rng => generated++ == 0 ? MinutesPerDay + 1 : rng.Next(MinutesPerDay + 1, (2 * MinutesPerDay) + 1),
            input => Assert.AreEqual(10.00m, ReturnedRental(input).LateFee));
    }

    [TestMethod, Criterion("F2", 3)]
    public void LateFee_WholeNumberOfDays_IsTenPerDayAfterTheFirst() =>
        CheckLateFee(3, new LateFeeCase(ExampleStart, 2 * MinutesPerDay),
            rng => rng.Next(3, 31) * MinutesPerDay,
            input => Assert.AreEqual(Oracle.LateFee(input.Minutes), ReturnedRental(input).LateFee));

    [TestMethod, Criterion("F2", 4)]
    public void LateFee_OneMinutePastWholeDays_StartsAnotherDay() =>
        CheckLateFee(4, new LateFeeCase(ExampleStart, (2 * MinutesPerDay) + 1),
            rng => (rng.Next(2, 31) * MinutesPerDay) + 1,
            input => Assert.AreEqual(Oracle.LateFee(input.Minutes), ReturnedRental(input).LateFee));

    [TestMethod, Criterion("F2", 5)]
    public void LateFee_AnyLongRental_IsTenPerStartedDayAfterTheFirst() =>
        CheckLateFee(5, new LateFeeCase(ExampleStart, (3 * MinutesPerDay) + 30),
            rng => rng.Next(MinutesPerDay + 1, MinutesPerThirtyDays + 1),
            input => Assert.AreEqual(Oracle.LateFee(input.Minutes), ReturnedRental(input).LateFee));

    [TestMethod, Criterion("F2", 6)]
    public void LateFee_LongRental_IsNotAddedToPrice() =>
        CheckLateFee(6, new LateFeeCase(ExampleStart, 25 * 60),
            rng => rng.Next(MinutesPerDay + 1, MinutesPerThirtyDays + 1),
            input =>
            {
                var rental = ReturnedRental(input);

                Assert.AreEqual(Oracle.Price(input.Minutes), rental.Price);
                Assert.AreEqual(Oracle.LateFee(input.Minutes), rental.LateFee);
            });

    [TestMethod, Criterion("F2", 7)]
    public void PriceFor_AnyDuration_IsUnchanged()
    {
        var example = new PriceCase(90, 0);
        Criterion.Check("F2", 7, example,
            rng =>
            {
                PriceCase generated;
                do
                {
                    generated = new PriceCase(rng.Next(0, MinutesPerThirtyDays + 1), rng.Next(0, 60));
                }
                while (generated == example);

                return generated;
            },
            input =>
            {
                var startedMinutes = input.Minutes + (input.Seconds > 0 ? 1 : 0);

                Assert.AreEqual(Oracle.Price(startedMinutes), Tariff.Standard.PriceFor(new TimeSpan(0, input.Minutes, input.Seconds)));
            });
    }

    // Generated cases get a random start; a case equal to the example (start and duration) is redrawn.
    private static void CheckLateFee(int number, LateFeeCase example, Func<Random, int> minutes, Action<LateFeeCase> verify) =>
        Criterion.Check("F2", number, example,
            rng =>
            {
                LateFeeCase generated;
                do
                {
                    generated = new LateFeeCase(EarliestStart.AddMinutes(rng.Next(0, StartRangeInMinutes + 1)), minutes(rng));
                }
                while (generated == example);

                return generated;
            },
            verify);

    private static Rental ReturnedRental(LateFeeCase input)
    {
        var rental = new Rental(memberId: 1, bikeId: 4, startStationId: 2, start: input.Start);
        rental.Return(input.Start.AddMinutes(input.Minutes), stationId: 3, Tariff.Standard);
        return rental;
    }
}

namespace BikeRental.Domain;

public class Rental
{
    public Rental(int memberId, int bikeId, int startStationId, DateTime start)
    {
        MemberId = memberId;
        BikeId = bikeId;
        StartStationId = startStationId;
        Start = start;
    }

    public int Id { get; private set; }
    public int MemberId { get; private set; }
    public int BikeId { get; private set; }
    public int StartStationId { get; private set; }
    public int? EndStationId { get; private set; }

    public DateTime Start { get; private set; }
    public DateTime? End { get; private set; }

    /// <summary>Price from the tariff, unrounded. Null while the rental is open.</summary>
    public decimal? Price { get; private set; }

    /// <summary>Late fee, unrounded. Null when no late fee applies.</summary>
    public decimal? LateFee { get; private set; }

    public bool IsOpen => End is null;

    public void Return(DateTime returnedAt, int stationId, Tariff tariff)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException($"Rental {Id} has already been returned.");
        }

        if (returnedAt < Start)
        {
            throw new ArgumentOutOfRangeException(nameof(returnedAt), "A rental cannot end before it starts.");
        }

        End = returnedAt;
        EndStationId = stationId;
        Price = tariff.PriceFor(returnedAt - Start);
    }
}

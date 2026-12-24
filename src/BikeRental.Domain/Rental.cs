namespace BikeRental.Domain;

/// <summary>One member using one bike, from start to return.</summary>
public class Rental(int memberId, int bikeId, int startStationId, DateTime start)
{
    public int Id { get; private set; }
    public int MemberId { get; private set; } = memberId;
    public int BikeId { get; private set; } = bikeId;
    public int StartStationId { get; private set; } = startStationId;
    public int? EndStationId { get; private set; }

    public DateTime Start { get; private set; } = start;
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

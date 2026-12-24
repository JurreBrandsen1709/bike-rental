using BikeRental.Application.Infrastructure;
using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BikeRental.Application;

/// <summary>Use cases for rentals. All times come from <see cref="IClock"/> (ADR 0001).</summary>
public partial class RentalService(BikeRentalDbContext db, IClock clock, ILogger<RentalService> logger)
{
    public async Task<ServiceResult<Rental>> StartAsync(int memberId, int bikeId)
    {
        if (!await db.Members.AnyAsync(m => m.Id == memberId))
        {
            return ServiceResult<Rental>.NotFound($"Member {memberId} does not exist.");
        }

        var bike = await db.Bikes.FindAsync(bikeId);
        if (bike is null)
        {
            return ServiceResult<Rental>.NotFound($"Bike {bikeId} does not exist.");
        }

        if (bike.StationId is not int stationId)
        {
            return ServiceResult<Rental>.Conflict($"Bike {bikeId} is already rented.");
        }

        var rental = new Rental(memberId, bikeId, stationId, clock.UtcNow);
        bike.StationId = null;
        db.Rentals.Add(rental);
        await db.SaveChangesAsync();
        LogRentalStarted(logger, rental.Id, memberId, bikeId, stationId);
        return ServiceResult<Rental>.Ok(rental);
    }

    public Task<List<Rental>> ListAsync() =>
        db.Rentals.AsNoTracking().OrderBy(r => r.Id).ToListAsync();

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental {RentalId} started for member {MemberId} with bike {BikeId} at station {StationId}")]
    private static partial void LogRentalStarted(ILogger logger, int rentalId, int memberId, int bikeId, int stationId);
}

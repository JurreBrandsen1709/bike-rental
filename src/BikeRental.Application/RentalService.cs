using BikeRental.Application.Infrastructure;
using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;

namespace BikeRental.Application;

public class RentalService(BikeRentalDbContext db, IClock clock)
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
        return ServiceResult<Rental>.Ok(rental);
    }

    public Task<List<Rental>> ListAsync() =>
        db.Rentals.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
}

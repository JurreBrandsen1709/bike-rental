using BikeRental.Application.Infrastructure;
using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;

namespace BikeRental.Application;

public class BikeService(BikeRentalDbContext db)
{
    public Task<List<Bike>> ListAsync() =>
        db.Bikes.AsNoTracking().OrderBy(b => b.Id).ToListAsync();
}

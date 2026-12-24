using BikeRental.Application.Infrastructure;
using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;

namespace BikeRental.Application;

/// <summary>Use cases for bikes.</summary>
public class BikeService(BikeRentalDbContext db)
{
    public Task<List<Bike>> ListAsync() =>
        db.Bikes.AsNoTracking().OrderBy(b => b.Id).ToListAsync();
}

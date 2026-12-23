using BikeRental.Application.Infrastructure;
using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;

namespace BikeRental.Application;

public class StationService(BikeRentalDbContext db)
{
    public Task<List<Station>> ListAsync() =>
        db.Stations.AsNoTracking().OrderBy(s => s.Id).ToListAsync();
}

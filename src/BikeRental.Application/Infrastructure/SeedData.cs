using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;

namespace BikeRental.Application.Infrastructure;

/// <summary>Seeds three stations and six bikes into an empty database.</summary>
public static class SeedData
{
    public static async Task SeedAsync(BikeRentalDbContext db)
    {
        if (await db.Stations.AnyAsync())
        {
            return;
        }

        var central = new Station { Name = "Central Station" };
        var market = new Station { Name = "Market Square" };
        var university = new Station { Name = "University" };
        db.Stations.AddRange(central, market, university);
        await db.SaveChangesAsync();

        db.Bikes.AddRange(
            new Bike { Code = "B-001", StationId = central.Id },
            new Bike { Code = "B-002", StationId = central.Id },
            new Bike { Code = "B-003", StationId = central.Id },
            new Bike { Code = "B-004", StationId = market.Id },
            new Bike { Code = "B-005", StationId = market.Id },
            new Bike { Code = "B-006", StationId = university.Id });
        await db.SaveChangesAsync();
    }
}

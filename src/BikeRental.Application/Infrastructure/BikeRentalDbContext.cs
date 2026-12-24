using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BikeRental.Application.Infrastructure;

/// <summary>EF Core database for members, bikes, stations and rentals. Only application services use it (ADR 0002).</summary>
public class BikeRentalDbContext(DbContextOptions<BikeRentalDbContext> options) : DbContext(options)
{
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Bike> Bikes => Set<Bike>();
    public DbSet<Station> Stations => Set<Station>();
    public DbSet<Rental> Rentals => Set<Rental>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        // SQLite has no time zone; every DateTime in this app is UTC.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();

    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}

using BikeRental.Application.Infrastructure;
using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BikeRental.Application;

/// <summary>Registers the Bike Rental services and initialises the database.</summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBikeRental(this IServiceCollection services)
    {
        // The connection string is read when the DbContext is created, so tests can override it.
        services.AddDbContext<BikeRentalDbContext>((sp, options) =>
            options.UseSqlite(sp.GetRequiredService<IConfiguration>().GetConnectionString("BikeRental")));

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(Tariff.Standard);

        services.AddScoped<MemberService>();
        services.AddScoped<BikeService>();
        services.AddScoped<StationService>();
        services.AddScoped<RentalService>();
        return services;
    }

    /// <summary>Creates the database if needed and seeds stations and bikes.</summary>
    public static async Task InitializeBikeRentalDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BikeRentalDbContext>();
        await db.Database.EnsureCreatedAsync();
        await SeedData.SeedAsync(db);
    }
}

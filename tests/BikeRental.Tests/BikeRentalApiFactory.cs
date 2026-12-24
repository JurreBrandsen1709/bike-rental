using BikeRental.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace BikeRental.Tests;

/// <summary>Runs the API against its own in-memory SQLite database and a <see cref="FakeClock"/>.</summary>
public sealed class BikeRentalApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString = $"Data Source=bikerental-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly string _environment;
    private readonly SqliteConnection _keepAlive;

    /// <param name="environment">The hosting environment. Tests run in Development unless they check Production behaviour.</param>
    public BikeRentalApiFactory(string environment = "Development")
    {
        _environment = environment;

        // A shared in-memory database lives as long as one connection to it is open.
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    public FakeClock Clock { get; } = new(new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseSetting("ConnectionStrings:BikeRental", _connectionString);
        builder.ConfigureTestServices(services => services.AddSingleton<IClock>(Clock));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _keepAlive.Dispose();
        }
    }
}

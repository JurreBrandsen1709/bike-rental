using System.Net.Http.Json;
using BikeRental.Api.Endpoints;

namespace BikeRental.Tests;

[TestClass]
public sealed class StationApiTests : IDisposable
{
    // MSTest creates a new instance of the class for every test, so every test gets its own database.
    private readonly BikeRentalApiFactory _factory = new();
    private readonly HttpClient _client;

    public StationApiTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private static readonly string[] SeededStationNames = ["Central Station", "Market Square", "University"];

    [TestMethod]
    public async Task ListStations_SeededDatabase_ReturnsSeededStations()
    {
        var stations = await _client.GetFromJsonAsync<List<StationResponse>>("/stations");

        Assert.AreSequenceEqual(SeededStationNames, stations!.Select(s => s.Name));
    }
}

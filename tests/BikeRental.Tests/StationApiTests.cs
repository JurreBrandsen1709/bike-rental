using System.Net.Http.Json;
using BikeRental.Api.Endpoints;

namespace BikeRental.Tests;

public class StationApiTests : IDisposable
{
    private readonly BikeRentalApiFactory _factory = new();
    private readonly HttpClient _client;

    public StationApiTests() => _client = _factory.CreateClient();

    [Fact]
    public async Task Lists_the_seeded_stations()
    {
        var stations = await _client.GetFromJsonAsync<List<StationResponse>>("/stations");

        Assert.Equal(["Central Station", "Market Square", "University"], stations!.Select(s => s.Name));
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}

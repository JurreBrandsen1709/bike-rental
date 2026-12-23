using System.Net;
using System.Net.Http.Json;
using BikeRental.Api.Endpoints;
using BikeRental.Application;
using Microsoft.Extensions.DependencyInjection;

namespace BikeRental.Tests;

public class RentalApiTests : IDisposable
{
    private readonly BikeRentalApiFactory _factory = new();
    private readonly HttpClient _client;

    public RentalApiTests() => _client = _factory.CreateClient();

    [Fact]
    public async Task Starting_a_rental_takes_the_bike_out_of_its_station()
    {
        var memberId = await CreateMemberAsync();

        var response = await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 4));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var rental = await response.Content.ReadFromJsonAsync<RentalResponse>();
        Assert.Equal(_factory.Clock.UtcNow, rental!.Start);
        Assert.Equal(2, rental.StartStationId);
        Assert.Null(rental.End);
        Assert.Null(rental.Price);

        var bikes = await _client.GetFromJsonAsync<List<BikeResponse>>("/bikes");
        Assert.Null(bikes!.Single(b => b.Id == 4).StationId);
    }

    [Fact]
    public async Task A_rented_bike_cannot_be_rented_again()
    {
        var memberId = await CreateMemberAsync();
        await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 1));

        var response = await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 1));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task List_rentals_returns_rentals()
    {
        var memberId = await CreateMemberAsync();
        await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 2));

        var rentals = await _client.GetFromJsonAsync<List<RentalResponse>>("/rentals");

        Assert.NotNull(rentals);
    }

    [Fact]
    public async Task Rental_service_starts_a_rental()
    {
        var memberId = await CreateMemberAsync();
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RentalService>();

        var result = await service.StartAsync(memberId, bikeId: 6);

        Assert.NotNull(result);
    }

    private async Task<int> CreateMemberAsync()
    {
        var response = await _client.PostAsJsonAsync("/members", new CreateMemberRequest("Grace Hopper", "grace@example.com"));
        var member = await response.Content.ReadFromJsonAsync<MemberResponse>();
        return member!.Id;
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}

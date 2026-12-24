using System.Net;
using System.Net.Http.Json;
using BikeRental.Api.Endpoints;
using BikeRental.Application;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace BikeRental.Tests;

[TestClass]
public sealed class RentalApiTests : IDisposable
{
    // MSTest creates a new instance of the class for every test, so every test gets its own database.
    private readonly BikeRentalApiFactory _factory = new();
    private readonly HttpClient _client;

    public RentalApiTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [TestMethod]
    public async Task StartRental_AvailableBike_TakesBikeOutOfStation()
    {
        var memberId = await CreateMemberAsync();

        var response = await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 4));

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var rental = await response.Content.ReadFromJsonAsync<RentalResponse>();
        Assert.AreEqual(_factory.Clock.UtcNow, rental!.Start);
        Assert.AreEqual(2, rental.StartStationId);
        Assert.IsNull(rental.End);
        Assert.IsNull(rental.Price);

        var bikes = await _client.GetFromJsonAsync<List<BikeResponse>>("/bikes");
        Assert.IsNull(bikes!.Single(b => b.Id == 4).StationId);
    }

    [TestMethod]
    public async Task StartRental_BikeAlreadyRented_ReturnsConflict()
    {
        var memberId = await CreateMemberAsync();
        await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 1));

        var response = await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 1));

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
    }

    [TestMethod]
    public async Task StartRental_UnknownMember_ReturnsNotFoundProblem()
    {
        var response = await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(MemberId: 999, BikeId: 1));

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.AreEqual(404, problem!.Status);
        Assert.AreEqual("Member 999 does not exist.", problem.Detail);
    }

    [TestMethod]
    public async Task StartRental_BikeAlreadyRented_ReturnsConflictProblem()
    {
        var memberId = await CreateMemberAsync();
        await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 1));

        var response = await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 1));

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.AreEqual(409, problem!.Status);
        Assert.AreEqual("Bike 1 is already rented.", problem.Detail);
    }

    [TestMethod]
    public async Task StartRental_NonPositiveMemberId_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(MemberId: 0, BikeId: 1));

        await MemberApiTests.AssertValidationProblemAsync(response, "MemberId");
        var rentals = await _client.GetFromJsonAsync<List<RentalResponse>>("/rentals");
        Assert.IsEmpty(rentals!);
    }

    [TestMethod]
    public async Task ListRentals_AfterStartingRental_ContainsRental()
    {
        var memberId = await CreateMemberAsync();
        await _client.PostAsJsonAsync("/rentals", new StartRentalRequest(memberId, BikeId: 2));

        var rentals = await _client.GetFromJsonAsync<List<RentalResponse>>("/rentals");

        var rental = Assert.ContainsSingle(rentals!);
        Assert.AreEqual(memberId, rental.MemberId);
        Assert.AreEqual(2, rental.BikeId);
        Assert.AreEqual(_factory.Clock.UtcNow, rental.Start);
        Assert.IsNull(rental.End);
    }

    [TestMethod]
    public async Task StartAsync_AvailableBike_ReturnsOkWithRental()
    {
        var memberId = await CreateMemberAsync();
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RentalService>();

        var result = await service.StartAsync(memberId, bikeId: 6);

        Assert.AreEqual(ResultStatus.Ok, result.Status);
        Assert.AreEqual(memberId, result.Value!.MemberId);
        Assert.AreEqual(6, result.Value.BikeId);
        Assert.AreEqual(3, result.Value.StartStationId);
        Assert.AreEqual(_factory.Clock.UtcNow, result.Value.Start);
    }

    private async Task<int> CreateMemberAsync()
    {
        var response = await _client.PostAsJsonAsync("/members", new CreateMemberRequest("Grace Hopper", "grace@example.com"));
        var member = await response.Content.ReadFromJsonAsync<MemberResponse>();
        return member!.Id;
    }
}

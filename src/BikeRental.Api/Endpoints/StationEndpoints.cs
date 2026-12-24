using BikeRental.Application;
using BikeRental.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace BikeRental.Api.Endpoints;

/// <summary>A station as the API returns it.</summary>
public sealed record StationResponse(int Id, string Name)
{
    public static StationResponse CreateFrom(Station station) => new(station.Id, station.Name);
}

/// <summary>HTTP endpoints for stations.</summary>
public static class StationEndpoints
{
    public static void MapStationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/stations", async Task<Ok<List<StationResponse>>> (StationService service) =>
            TypedResults.Ok((await service.ListAsync()).Select(StationResponse.CreateFrom).ToList()))
            .WithName("ListStations")
            .WithSummary("Lists all stations.");
    }
}

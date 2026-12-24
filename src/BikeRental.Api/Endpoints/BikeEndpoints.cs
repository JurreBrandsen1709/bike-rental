using BikeRental.Application;
using BikeRental.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace BikeRental.Api.Endpoints;

/// <summary>A bike as the API returns it; <c>StationId</c> is null while the bike is out on a rental.</summary>
public sealed record BikeResponse(int Id, string Code, int? StationId)
{
    public static BikeResponse CreateFrom(Bike bike) => new(bike.Id, bike.Code, bike.StationId);
}

/// <summary>HTTP endpoints for bikes.</summary>
public static class BikeEndpoints
{
    public static void MapBikeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/bikes", async Task<Ok<List<BikeResponse>>> (BikeService service) =>
            TypedResults.Ok((await service.ListAsync()).Select(BikeResponse.CreateFrom).ToList()))
            .WithName("ListBikes")
            .WithSummary("Lists all bikes; a bike out on a rental has no station.");
    }
}

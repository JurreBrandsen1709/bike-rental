using BikeRental.Application;
using BikeRental.Domain;

namespace BikeRental.Api.Endpoints;

public sealed record StationResponse(int Id, string Name)
{
    public static StationResponse From(Station station) => new(station.Id, station.Name);
}

public static class StationEndpoints
{
    public static void MapStationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/stations", async (StationService service) =>
            (await service.ListAsync()).Select(StationResponse.From));
    }
}

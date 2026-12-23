using BikeRental.Application;
using BikeRental.Domain;

namespace BikeRental.Api.Endpoints;

public sealed record BikeResponse(int Id, string Code, int? StationId)
{
    public static BikeResponse From(Bike bike) => new(bike.Id, bike.Code, bike.StationId);
}

public static class BikeEndpoints
{
    public static void MapBikeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/bikes", async (BikeService service) =>
            (await service.ListAsync()).Select(BikeResponse.From));
    }
}

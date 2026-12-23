using BikeRental.Application;
using BikeRental.Domain;

namespace BikeRental.Api.Endpoints;

public sealed record StartRentalRequest(int MemberId, int BikeId);

public sealed record RentalResponse(
    int Id,
    int MemberId,
    int BikeId,
    int StartStationId,
    int? EndStationId,
    DateTime Start,
    DateTime? End,
    decimal? Price,
    decimal? LateFee)
{
    // Money leaves the system here, so this is where it is rounded to cents (ADR 0003).
    public static RentalResponse From(Rental rental) => new(
        rental.Id,
        rental.MemberId,
        rental.BikeId,
        rental.StartStationId,
        rental.EndStationId,
        rental.Start,
        rental.End,
        rental.Price is decimal price ? Money.RoundToCents(price) : null,
        rental.LateFee is decimal lateFee ? Money.RoundToCents(lateFee) : null);
}

public static class RentalEndpoints
{
    public static void MapRentalEndpoints(this IEndpointRouteBuilder app)
    {
        var rentals = app.MapGroup("/rentals");

        rentals.MapPost("/", async (StartRentalRequest request, RentalService service) =>
        {
            var result = await service.StartAsync(request.MemberId, request.BikeId);
            return result.ToHttp(rental => Results.Created($"/rentals/{rental.Id}", RentalResponse.From(rental)));
        });

        rentals.MapGet("/", async (RentalService service) =>
            (await service.ListAsync()).Select(RentalResponse.From));
    }
}

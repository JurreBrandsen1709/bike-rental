using System.ComponentModel.DataAnnotations;
using BikeRental.Application;
using BikeRental.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace BikeRental.Api.Endpoints;

/// <summary>Request body to start a rental.</summary>
public sealed record StartRentalRequest(
    [property: Range(1, int.MaxValue)] int MemberId,
    [property: Range(1, int.MaxValue)] int BikeId);

/// <summary>A rental as the API returns it, with money rounded to cents (ADR 0003).</summary>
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
    public static RentalResponse CreateFrom(Rental rental) => new(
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

/// <summary>HTTP endpoints for rentals.</summary>
public static class RentalEndpoints
{
    public static void MapRentalEndpoints(this IEndpointRouteBuilder app)
    {
        var rentals = app.MapGroup("/rentals");

        rentals.MapPost("/", async Task<Results<Created<RentalResponse>, ProblemHttpResult>> (StartRentalRequest request, RentalService service) =>
        {
            var result = await service.StartAsync(request.MemberId, request.BikeId);
            return result.ToHttp(rental => TypedResults.Created(new Uri($"/rentals/{rental.Id}", UriKind.Relative), RentalResponse.CreateFrom(rental)));
        })
            .WithValidation<StartRentalRequest>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("StartRental")
            .WithSummary("Starts a rental: the member takes the bike out of its station.");

        rentals.MapGet("/", async Task<Ok<List<RentalResponse>>> (RentalService service) =>
            TypedResults.Ok((await service.ListAsync()).Select(RentalResponse.CreateFrom).ToList()))
            .WithName("ListRentals")
            .WithSummary("Lists all rentals, open and returned.");
    }
}

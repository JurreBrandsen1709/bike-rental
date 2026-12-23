using BikeRental.Application;
using BikeRental.Domain;

namespace BikeRental.Api.Endpoints;

public sealed record CreateMemberRequest(string Name, string Email);

public sealed record MemberResponse(int Id, string Name, string Email)
{
    public static MemberResponse From(Member member) => new(member.Id, member.Name, member.Email);
}

public static class MemberEndpoints
{
    public static void MapMemberEndpoints(this IEndpointRouteBuilder app)
    {
        var members = app.MapGroup("/members");

        members.MapPost("/", async (CreateMemberRequest request, MemberService service) =>
        {
            var result = await service.CreateAsync(request.Name, request.Email);
            return result.ToHttp(member => Results.Created($"/members/{member.Id}", MemberResponse.From(member)));
        });

        members.MapGet("/", async (MemberService service) =>
            (await service.ListAsync()).Select(MemberResponse.From));
    }
}

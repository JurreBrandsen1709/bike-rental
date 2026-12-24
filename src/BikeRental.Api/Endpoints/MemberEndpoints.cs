using System.ComponentModel.DataAnnotations;
using BikeRental.Application;
using BikeRental.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace BikeRental.Api.Endpoints;

/// <summary>Request body to register a member.</summary>
public sealed record CreateMemberRequest(
    [property: Required] string Name,
    [property: Required, EmailAddress] string Email);

/// <summary>A member as the API returns it.</summary>
public sealed record MemberResponse(int Id, string Name, string Email)
{
    public static MemberResponse CreateFrom(Member member) => new(member.Id, member.Name, member.Email);
}

/// <summary>HTTP endpoints for members.</summary>
public static class MemberEndpoints
{
    public static void MapMemberEndpoints(this IEndpointRouteBuilder app)
    {
        var members = app.MapGroup("/members");

        members.MapPost("/", async Task<Created<MemberResponse>> (CreateMemberRequest request, MemberService service) =>
        {
            var member = await service.CreateAsync(request.Name, request.Email);
            return TypedResults.Created(new Uri($"/members/{member.Id}", UriKind.Relative), MemberResponse.CreateFrom(member));
        })
            .WithValidation<CreateMemberRequest>()
            .WithName("CreateMember")
            .WithSummary("Registers a member.");

        members.MapGet("/", async Task<Ok<List<MemberResponse>>> (MemberService service) =>
            TypedResults.Ok((await service.ListAsync()).Select(MemberResponse.CreateFrom).ToList()))
            .WithName("ListMembers")
            .WithSummary("Lists all members.");
    }
}

using System.Net;
using System.Net.Http.Json;
using BikeRental.Api.Endpoints;

namespace BikeRental.Tests;

public class MemberApiTests : IDisposable
{
    private readonly BikeRentalApiFactory _factory = new();
    private readonly HttpClient _client;

    public MemberApiTests() => _client = _factory.CreateClient();

    [Fact]
    public async Task Create_member_returns_created()
    {
        var response = await _client.PostAsJsonAsync("/members", new CreateMemberRequest("Ada Lovelace", "ada@example.com"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Created_member_shows_up_in_the_member_list()
    {
        await _client.PostAsJsonAsync("/members", new CreateMemberRequest("Ada Lovelace", "ada@example.com"));

        var members = await _client.GetFromJsonAsync<List<MemberResponse>>("/members");

        var member = Assert.Single(members!);
        Assert.Equal("Ada Lovelace", member.Name);
        Assert.Equal("ada@example.com", member.Email);
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}

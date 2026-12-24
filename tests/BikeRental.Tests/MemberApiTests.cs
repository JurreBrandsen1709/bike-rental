using System.Net;
using System.Net.Http.Json;
using System.Text;
using BikeRental.Api.Endpoints;
using Microsoft.AspNetCore.Http;

namespace BikeRental.Tests;

[TestClass]
public sealed class MemberApiTests : IDisposable
{
    // MSTest creates a new instance of the class for every test, so every test gets its own database.
    private readonly BikeRentalApiFactory _factory = new();
    private readonly HttpClient _client;

    public MemberApiTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [TestMethod]
    public async Task CreateMember_ValidRequest_ReturnsCreated()
    {
        var response = await _client.PostAsJsonAsync("/members", new CreateMemberRequest("Ada Lovelace", "ada@example.com"));

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
    }

    [TestMethod]
    public async Task ListMembers_AfterCreatingMember_ContainsMember()
    {
        await _client.PostAsJsonAsync("/members", new CreateMemberRequest("Ada Lovelace", "ada@example.com"));

        var members = await _client.GetFromJsonAsync<List<MemberResponse>>("/members");

        var member = Assert.ContainsSingle(members!);
        Assert.AreEqual("Ada Lovelace", member.Name);
        Assert.AreEqual("ada@example.com", member.Email);
    }

    [TestMethod]
    public async Task CreateMember_EmptyName_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/members", new CreateMemberRequest("", "ada@example.com"));

        await AssertValidationProblemAsync(response, "Name");
    }

    [TestMethod]
    public async Task CreateMember_WhitespaceName_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/members", new CreateMemberRequest("   ", "ada@example.com"));

        await AssertValidationProblemAsync(response, "Name");
    }

    [TestMethod]
    public async Task CreateMember_InvalidEmail_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/members", new CreateMemberRequest("Ada Lovelace", "not-an-email"));

        await AssertValidationProblemAsync(response, "Email");
    }

    [TestMethod]
    public async Task CreateMember_MalformedJson_ReturnsBadRequestProblem()
    {
        using var body = new StringContent("{ \"name\": ", Encoding.UTF8, "application/json");

        var response = await _client.PostAsync(new Uri("/members", UriKind.Relative), body);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [TestMethod]
    [DataRow("Development")]
    [DataRow("Production")]
    public async Task CreateMember_NoBody_ReturnsBadRequestProblem(string environment)
    {
        using var factory = new BikeRentalApiFactory(environment);
        using var client = factory.CreateClient();
        using var body = new StringContent("", Encoding.UTF8, "application/json");

        var response = await client.PostAsync(new Uri("/members", UriKind.Relative), body);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    internal static async Task AssertValidationProblemAsync(HttpResponseMessage response, string field)
    {
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        Assert.IsTrue(problem!.Errors.ContainsKey(field), $"Expected a validation error for {field}, got: {string.Join(", ", problem.Errors.Keys)}");
    }
}

using System.Net;
using System.Text.Json;

namespace BikeRental.Tests;

[TestClass]
public sealed class OpenApiTests : IDisposable
{
    private static readonly string[] Routes = ["/members", "/bikes", "/stations", "/rentals"];

    private readonly BikeRentalApiFactory _factory = new();
    private readonly HttpClient _client;

    public OpenApiTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [TestMethod]
    public async Task GetOpenApiDocument_Default_DescribesAllRoutes()
    {
        var response = await _client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        foreach (var route in Routes)
        {
            Assert.IsTrue(paths.TryGetProperty(route, out _), $"The OpenAPI document has no path {route}.");
        }
    }

    [TestMethod]
    public async Task GetOpenApiDocument_StartRental_DescribesProblemResponses()
    {
        var response = await _client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var responses = document.RootElement.GetProperty("paths").GetProperty("/rentals").GetProperty("post").GetProperty("responses");
        foreach (var status in new[] { "201", "400", "404", "409" })
        {
            Assert.IsTrue(responses.TryGetProperty(status, out _), $"POST /rentals does not document a {status} response.");
        }
    }
}

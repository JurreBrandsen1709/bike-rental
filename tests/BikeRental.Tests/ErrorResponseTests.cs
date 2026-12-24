using System.Net;

namespace BikeRental.Tests;

[TestClass]
public sealed class ErrorResponseTests : IDisposable
{
    private readonly BikeRentalApiFactory _factory = new();
    private readonly HttpClient _client;

    public ErrorResponseTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [TestMethod]
    public async Task GetUnknownRoute_NoEndpoint_ReturnsNotFoundProblem()
    {
        var response = await _client.GetAsync(new Uri("/does-not-exist", UriKind.Relative));

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}

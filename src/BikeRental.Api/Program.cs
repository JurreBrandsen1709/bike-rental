using BikeRental.Api.Endpoints;
using BikeRental.Application;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddBikeRental();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();
await app.Services.InitializeBikeRentalDatabaseAsync();

// Unhandled exceptions and bare status codes (such as an unknown route) also come back as ProblemDetails.
app.UseExceptionHandler();
app.UseStatusCodePages();

// The OpenAPI document is served at /openapi/v1.json.
app.MapOpenApi();

app.MapMemberEndpoints();
app.MapBikeEndpoints();
app.MapStationEndpoints();
app.MapRentalEndpoints();

await app.RunAsync();

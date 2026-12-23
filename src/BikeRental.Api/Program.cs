using BikeRental.Api.Endpoints;
using BikeRental.Application;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddBikeRental();

var app = builder.Build();
await app.Services.InitializeBikeRentalDatabaseAsync();

app.MapMemberEndpoints();
app.MapBikeEndpoints();
app.MapStationEndpoints();
app.MapRentalEndpoints();

app.Run();

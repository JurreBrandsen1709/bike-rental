# BikeRental

A small city bike rental API that you'll use in the labs. Members rent a bike at a station and return it at any station. A rental has a start, an end, a price and maybe a late fee.

The code is deliberately ordinary, and follows the Info Support .NET guidance: a .NET 10 minimal API, EF Core with SQLite, and MSTest tests. Errors are ProblemDetails, requests are validated with DataAnnotations, and the API publishes an OpenAPI document. Everything runs locally without Docker. Where the code deviates from the guidance on purpose, an ADR in `docs/adr/` says why.

## This repo has no agent harness yet, on purpose

There's no `CLAUDE.md`, `AGENTS.md`, `.claude/` or `.github/` folder with instructions, prompts, skills or hooks. That's the starting point of the labs: you'll run an agent on this repo as it is, measure the result, then add one harness element per lab and measure again.

## What you need

- .NET SDK 10 or 11 (`dotnet --version` shows 10.x or 11.x). The code targets .NET 10 (LTS); `global.json` needs at least SDK 10.0.100. It runs on the .NET 10 runtime when that is installed, otherwise on .NET 11.
- git
- bash with `python3` or `jq`, or PowerShell 7, for the measure script

## Build, test, run

```bash
dotnet build
dotnet test
dotnet run --project src/BikeRental.Api
```

The API listens on http://localhost:5080 and creates `bikerental.db` in `src/BikeRental.Api/`. On first start it seeds three stations and six bikes. Delete the `.db` file to start over.

Try it:

```bash
curl localhost:5080/stations
curl -X POST localhost:5080/members -H 'content-type: application/json' -d '{"name":"Ada","email":"ada@example.com"}'
curl -X POST localhost:5080/rentals -H 'content-type: application/json' -d '{"memberId":1,"bikeId":4}'
curl localhost:5080/rentals
```

## Endpoints today

| Method | Route | What it does |
|---|---|---|
| POST | `/members` | Create a member (`name`, `email`) |
| GET | `/members` | List members |
| GET | `/bikes` | List bikes; `stationId` is null while a bike is out on a rental |
| GET | `/stations` | List stations |
| POST | `/rentals` | Start a rental (`memberId`, `bikeId`) |
| GET | `/rentals` | List rentals |
| GET | `/openapi/v1.json` | The OpenAPI document for all endpoints |

Errors come back as ProblemDetails (`application/problem+json`): the reason is in `detail`, and an invalid request lists its problems per field in `errors`.

Returning a bike isn't there yet. That's feature F1.

## Folder map

| Path | What's in it |
|---|---|
| `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig` | SDK version, shared build settings and analyzers, central package versions, coding conventions |
| `src/BikeRental.Domain/` | Entities (`Member`, `Bike`, `Station`, `Rental`), `Tariff`, `Money`, and the clock (`IClock`, `SystemClock`) |
| `src/BikeRental.Application/` | Application services that hold the use cases, and `ServiceResult` |
| `src/BikeRental.Application/Infrastructure/` | `BikeRentalDbContext` and the seed data |
| `src/BikeRental.Api/` | `Program.cs` and the endpoints, one file per area in `Endpoints/`, plus `ResultMapping` and `ValidationFilter` |
| `tests/BikeRental.Tests/` | MSTest unit tests and API tests with `WebApplicationFactory` and `FakeClock`, named `<Function>_<Condition>_<ExpectedResult>` |
| `docs/adr/` | Architecture decisions: the clock, endpoints call services, money as decimal, three projects, ProblemDetails and validation, logging, no migrations |
| `docs/GLOSSARY.md` | The domain words to use, and the words we avoid |
| `features.json` | The backlog: six features with acceptance criteria and allowed paths |
| `tools/measure/` | One command that scores a run; see its README |

## Measuring a run

From the root of your working folder, in two steps:

```bash
tools/measure/measure.sh start F2    # before the agent starts
tools/measure/measure.sh F2          # after the run
```

In PowerShell 7, use `pwsh tools/measure/measure.ps1` with the same arguments.

The first command records where the run starts. The second prints a receipt: points per acceptance criterion and the deductions. Only the first measurement after `start` counts. Fetch first (`git fetch origin`), because the scorer comes from `origin/main`. See `tools/measure/README.md` for the points, the log and how to compare two runs.

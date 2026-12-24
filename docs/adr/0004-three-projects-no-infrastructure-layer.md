# 0004 Three projects, no separate infrastructure layer

Status: accepted

## Context

The Info Support .NET sample apps use an onion architecture with four layers: Domain, Application, API and Infrastructure. Each external dependency gets an interface in an inner layer and an implementation in Infrastructure, for example a repository interface per entity.

Bike Rental has four entities and simple queries. EF Core's `DbContext` is already a unit of work with a repository per entity (`DbSet<T>`). The Info Support EF Core guidance says never to mock your `DbContext`, because only a real database shows SQL problems, and the cross-cutting concerns guidance warns against abstracting before code is reused in at least three places.

## Decision

The solution keeps three projects:

- `BikeRental.Domain`: entities and rules, with no dependencies at all.
- `BikeRental.Application`: use cases in application services, which use `BikeRentalDbContext` directly. The `DbContext` and seed data live in its `Infrastructure` folder.
- `BikeRental.Api`: endpoints that translate HTTP to service calls (ADR 0002).

Dependencies point inwards: Api → Application → Domain. There are no repository interfaces and no separate Infrastructure project.

## Consequences

- A feature touches a service, its endpoint file and tests, not four layers.
- Services are tested through the API with a real (in-memory SQLite) database, not with mocks.
- If the app ever needs a second data store or a message broker, introduce an interface and an Infrastructure project at that point, with a new ADR.

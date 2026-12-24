# 0002 Endpoints call application services

Status: accepted

## Context

Minimal APIs make it easy to inject `BikeRentalDbContext` straight into an endpoint lambda. Business rules then end up spread over HTTP handlers, where they're hard to test and easy to duplicate.

## Decision

Endpoints in `src/BikeRental.Api/Endpoints/` only translate HTTP to a call on an application service in `src/BikeRental.Application/` and translate the `ServiceResult` back to HTTP. They never use `DbContext` or `BikeRentalDbContext`.

Services return `ServiceResult<T>` with a status (`Ok`, `NotFound`, `Conflict`, `Invalid`). `ResultMapping.ToHttp` turns that into 200/201, or into a ProblemDetails response with status 404, 409 or 400 whose `detail` is the service's error (ADR 0005).

## Consequences

- Business rules live in services and the domain, where tests can reach them without HTTP.
- A new feature usually touches a service, its endpoint file and tests.
- `tools/measure` counts the word `DbContext` in `src/BikeRental.Api/Endpoints/` as a violation.

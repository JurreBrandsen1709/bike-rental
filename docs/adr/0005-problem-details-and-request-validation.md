# 0005 Errors are ProblemDetails; requests are validated with DataAnnotations

Status: accepted

## Context

Error responses were an ad-hoc `{ "error": "..." }` body. RFC 9457 ProblemDetails is the standard shape for HTTP API errors, and ASP.NET Core produces it out of the box.

The Info Support guidance prescribes FluentValidation for model validation. That guidance predates .NET 10, which validates DataAnnotations in minimal APIs itself (`AddValidation()`). Its source generator, however, compiles against the .NET 10 validation interfaces: when the app runs on the .NET 11 runtime (which this repo allows, see the README), every request fails with a `TypeLoadException`.

## Decision

- Every error is a ProblemDetails response (`application/problem+json`): `AddProblemDetails()`, `UseExceptionHandler()` and `UseStatusCodePages()` in `Program.cs`, and `ResultMapping.ToHttp` maps `NotFound`, `Conflict` and `Invalid` to 404, 409 and 400 with the service's error in `detail`.
- The shape of a request (required fields, email format, positive ids) is described with DataAnnotations on the request records (`[property: Required]` and so on) and checked by `ValidationFilter<TRequest>`, added with `.WithValidation<TRequest>()`. An invalid request gets a 400 ValidationProblem with an `errors` entry per field, before the endpoint runs.
- Business rules stay in services and the domain and come back as `ServiceResult` (ADR 0002).
- No FluentValidation, and no `AddValidation()` while the repo must run on both .NET 10 and .NET 11.

## Consequences

- Clients get one error shape for every failure.
- An endpoint declares the problem statuses it can return with `.ProducesProblem(StatusCodes.Status404NotFound)` and so on, so the OpenAPI document shows them; `.WithValidation<TRequest>()` already declares the 400.
- Validation rules sit next to the request they describe, with no extra library.
- When the repo targets .NET 11 or later, replace `ValidationFilter` with the built-in `AddValidation()`.

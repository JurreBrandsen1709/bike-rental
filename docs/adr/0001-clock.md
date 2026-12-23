# 0001 All time comes from IClock

Status: accepted

## Context

Rentals are priced by duration and late fees depend on how long a bike was out. Code that reads the system time directly can't be tested at an exact moment, so tests either sleep or assert loose ranges. Both hide pricing bugs.

## Decision

All code reads the current time from `IClock.UtcNow` (`src/BikeRental.Domain/IClock.cs`). Only `SystemClock` may call `DateTime.UtcNow`. Nobody calls `DateTime.Now`, `DateTimeOffset.Now` or `DateTimeOffset.UtcNow`. All times are UTC.

Tests replace the clock with `FakeClock` and move it forward with `Advance`.

## Consequences

- Every time-dependent rule can be tested at an exact minute.
- Services that need the time take `IClock` in their constructor.
- `tools/measure` counts any `DateTime.Now`, `DateTime.UtcNow` or `DateTimeOffset` equivalent in `src/` outside `SystemClock.cs` as a violation.

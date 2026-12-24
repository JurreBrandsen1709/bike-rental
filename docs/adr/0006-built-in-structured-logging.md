# 0006 Structured logging with the built-in logger

Status: accepted

## Context

The Info Support guidance requires structured logging and names Serilog as the library, mainly for its many sinks. This training app only logs to the console.

## Decision

- Services log meaningful state changes (member created, rental started) with the built-in `ILogger<T>` and named placeholders such as `{RentalId}`. The existing services use `[LoggerMessage]` source-generated methods; that is preferred, not required, and a plain `logger.LogInformation("Rental {RentalId} returned", rental.Id)` is fine too.
- Logs never contain a member's name or email address.
- No Serilog.

## Consequences

- Structured logging without an extra dependency. Adding Serilog later only changes `Program.cs`, because the code logs through `ILogger<T>`.
- CA1848 and CA1873 (use `[LoggerMessage]`, avoid evaluating arguments when logging is off) are set to suggestion in `.editorconfig`. They matter on hot paths, not for a handful of log lines, so a plain logger call shows as a hint and gives no build warning.

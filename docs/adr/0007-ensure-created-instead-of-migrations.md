# 0007 EnsureCreated instead of EF Core migrations

Status: accepted

## Context

Production apps manage their database schema with EF Core migrations. In this repo the labs change the model (F4 adds a station capacity, F6 a late fee payment time), and `tools/measure` counts the lines a run adds under `src/`.

## Decision

The app creates its database with `EnsureCreated` and seeds it on start. There are no migrations. Delete `bikerental.db` after a model change.

## Consequences

- A lab feature that changes the model only changes the entity and the seed, so the measured line count reflects the feature, not generated migration files.
- This is not how to manage a production schema. A real app would use migrations and apply them with a migration bundle or script, not at startup.

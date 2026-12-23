# 0003 Money is decimal, rounded to cents only at the boundary

Status: accepted

## Context

Prices come from a per-minute share of an hourly tariff, so intermediate amounts often have more than two decimals (100 minutes at €2.50 an hour is €4.1666...). `double` can't represent cents exactly, and rounding every step makes totals drift.

## Decision

All amounts are `decimal`. The domain and services keep amounts unrounded. Rounding to cents happens once, where money leaves the system: in the API response mapping, with `Money.RoundToCents` (two decimals, halves away from zero).

## Consequences

- Sums such as a monthly total add unrounded amounts and round the total once.
- Never use `double` or `float` for money, and don't call `Math.Round` on money inside the domain or services.
- Tests compare money with exact `decimal` literals such as `3.75m`, never with a tolerance.

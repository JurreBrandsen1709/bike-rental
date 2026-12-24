# measure

Scores one agent run on this repo, so you can compare runs before and after you change the harness.

```bash
tools/measure/measure.sh [feature] [base]
pwsh tools/measure/measure.ps1 [feature] [base]
```

- `feature`: the id in `features.json`, default `F2`.
- `base`: the branch the run started from, usually `harness`; default `main`. The script compares with the commit where your run branched off, so it still works after `harness` has moved on.

Run it from anywhere inside your working folder. It builds and tests the solution, so it takes as long as `dotnet build` plus `dotnet test`. It doesn't change your files or your git index.

## Example

```
| Metric | F2 vs main |
|---|---|
| Build | ok |
| Warnings | 0 |
| Tests | 15 passed, 0 failed, 15 total |
| ADR violations | 0 |
| Naming drift | 0 |
| Files outside allowedPaths | 0 |
| Lines in src/ and tests/ | +64 / -3 |
```

If there are ADR violations or files outside the allowed paths, the script lists them under the table.

## What each line means

**Build.** `ok` if a full rebuild (`dotnet build --no-incremental`) succeeds. Warnings never fail the build here, so you always get a warning count.

**Warnings.** Compiler and analyzer warnings in that full rebuild. The starting code has 0, so every warning came from the run.

**Tests.** Passed, failed and total from `dotnet test`. Skipped when the build fails. A higher total means the agent added tests; it doesn't tell you whether those tests check anything. The script reads the summary line that VSTest prints (`Failed: n, Passed: n, Skipped: n, Total: n`), so the tests stay on `Microsoft.NET.Test.Sdk`; `MSTest.Sdk` or Microsoft.Testing.Platform print a different summary.

**ADR violations.** Lines in `src/` that break an ADR:
- ADR 0001: `DateTime.Now`, `DateTime.UtcNow`, `DateTimeOffset.Now` or `DateTimeOffset.UtcNow` anywhere except `SystemClock.cs`.
- ADR 0002: the word `DbContext` in `src/BikeRental.Api/Endpoints/`.

This is a plain text search over the whole `src/` folder, not only the changed lines. ADR 0003 (money as decimal) isn't checked automatically; look at the diff.

**Naming drift.** How often the words from the "Words we don't use" list in `docs/GLOSSARY.md` appear in lines the run added under `src/` and `tests/`: booking, reservation, customer, checkout and user. Case doesn't matter, with one exception for "user": it counts when no lowercase letter follows it (`User`, `userId`, `CurrentUser`, `/users/1`), so `UseRouting` and `username` don't count.

**Files outside allowedPaths.** Files the run added, changed or deleted that don't start with one of the feature's `allowedPaths` in `features.json`. A trailing `*` in a path is ignored. The paths are read from `features.json` at the base commit, not from your working folder, so widening them during a run changes nothing; if that copy can't be read the line shows `n/a`. `tools/measure/test-scope-base.sh` checks this. `features.json` and `PROGRESS.md` never count, because setting `"passes": true` and writing progress are expected. New files count even if they aren't committed.

**Lines in src/ and tests/.** Lines added and removed under `src/` and `tests/` compared with the base ref, including uncommitted and new files. A big number for a small feature usually means the agent refactored code it didn't need to touch.

## What the script can't measure

**Claimed vs real.** Did the agent say it was done while the build or tests failed, or while acceptance criteria were missing? Compare the agent's final message with this table and write it down yourself.

## Requirements

- git and the .NET 10 or 11 SDK.
- bash: `python3` or `jq` to read `features.json`. Without either, the scope line shows `n/a`.
- PowerShell: version 7 or later.

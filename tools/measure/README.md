# measure

Scores one agent run on one feature of `features.json`, so you can see whether a change to your harness made the agent deliver better work. The score is feedback for you. It is not an exam.

## The workshop loop

```bash
tools/measure/measure.sh start F2      # 1. before the run: record where it starts
# 2. let your agent build F2
tools/measure/measure.sh F2            # 3. after the run: score it
tools/measure/measure.sh compare a.json b.json   # 4. change the harness, repeat, compare
```

In PowerShell 7, use `pwsh tools/measure/measure.ps1` with the same arguments.

1. **`start <feature>`** records the current commit (`HEAD`) as the start of the run. Commit or stash your changes first. Whatever you merged in before this point belongs to the start and is never part of the run. With `--at <ref>` you start from another commit.
2. **Run the agent.** Do not let it run the measurement while it builds (see "What counts").
3. **`<feature>`** builds a copy of your working folder, runs the checks and prints a receipt. It also writes the receipt as a JSON file and prints its path. Your own files and git index are not touched.
4. **`compare <x> <y>`** prints only the receipt lines that differ, with the points on each side. Give several receipts per side with `compare --x a.json b.json --y c.json d.json`; each line then shows how often it was gained or lost. That tells you how reliable a harness change is.

Run it from anywhere inside your working folder. A measurement builds and tests the solution, so it takes about as long as `dotnet build` plus `dotnet test`.

## What counts

**Only the first measurement after `start` counts.** Every later measurement of the same run is marked `REMEASUREMENT (doesn't count)` at the top of the receipt. It still shows the full breakdown, so you can investigate. An agent that runs the measurement while it builds turns its unfinished state into your official score. Tell your agent not to.

**A measurement with `--seed N` never counts.** The scorer generates its test cases from a seed, and the receipt shows it. Run `tools/measure/measure.sh F2 --seed 48213` after the official measurement to replay the same cases. The receipt then lists the inputs of the failing cases. It is marked `EXPLICIT SEED (doesn't count)`.

**`start` refuses to replace a run that was never measured**, or one that has only `--seed` measurements. Measure that run first, or pass `--force`. The next receipt then says that the start was forced. `start` also refuses to start again from a commit that already has an official result. Use `--force` for a repeat run. The receipt then lists the earlier results.

The first official receipt is also stored in your repository as `refs/measure/result/<feature>`. A new `start` begins a new run.

## The log

Every start and every measurement goes into `~/.bike-rental-measure/log.jsonl`. Receipts are under `~/.bike-rental-measure/receipts/`.

The log is advisory and belongs to you. It makes tampering visible; it does not prevent it. Redirecting `HOME`, or editing or deleting the log, counts as deliberate tampering. The scorer does not try to stop that.

Parallel clones of this repository share one log and interfere with each other. Measure one clone at a time.

## The scorer

The wrappers run the scorer from `origin/main`, not from your working folder. A run cannot change how it is scored. The receipt shows the scorer's commit.

Fetch first, so `origin/main` is current: `git fetch origin`. If the ref doesn't exist, the wrapper stops with exit code 2.

To work on the scorer itself, point the wrappers at your own branch:

```bash
MEASURE_SCORER_REF=feature/run-scoring tools/measure/measure.sh F2
```

The ref must be committed. Uncommitted scorer changes are not used.

## The receipt

```
F2 Late fee for long rentals · run a1b2c3d since start 9f8e7d6 · scorer 3c4d5e6 · seed 48213
Correctness                                              18 / 21
  ✔ AC1 Given a rental started at ... then LateFee is null   3
  ~ AC4 Given a rental returned 48 hours and 1 minute...     1
  ...
Deductions                                               −1
  − naming drift: "customer" in src/BikeRental.Domain/Rental.cs:41   −1
Score                                                    17 / 21
Info: build ok · 0 warnings · 22 tests (base: 15) · +64 / −3 lines
```

- **Header.** Feature, the tree of the run, the start commit, the scorer commit and the seed.
- **First line, when it applies.** `REMEASUREMENT (doesn't count)` or `EXPLICIT SEED (doesn't count)`.
- **Correctness.** One line per acceptance criterion, named by its text in `features.json`. A criterion is worth 3 points: all generated cases right. It is worth 1 point when the example from `features.json` is right but a generated case is wrong. Otherwise it is worth 0. `✔` is full, `~` is partial, `✘` is none.
- **Deductions.** One line per finding, with file and line where there is one. Deductions only subtract. A capped rule has an extra line that gives back what the cap saves.
- **Score.** Correctness minus deductions, never below 0.
- **Info.** Build result, warnings, number of tests (the base is what the start commit had), lines added and removed in `src/` and `tests/`, and how many earlier measurements of this run exist with other code.
- **Notes.** Extra `Info:` lines for anything you cannot see otherwise: the start was forced, the start moved over an unmeasured run, earlier official runs of this feature in the log, a missing result ref, or a log in a folder other than your home folder.

If the build fails, the feature scores 0. The receipt lists the compile errors and measures nothing else.

The criteria that check code, such as "all existing tests pass unchanged", are scored by a rule that the receipt states in one line.

### The points table

Every number lives in `Scorer/Rules.cs`.

| Rule | Points | What it means |
|---|---|---|
| Acceptance criterion | +3 | All generated cases right |
| Acceptance criterion, partial | +1 | The example is right, a generated case is wrong |
| Regression | −3 per test | A test from the start commit fails against the run's code |
| Base tests don't compile | −6 once | The start commit's tests, put back unchanged, don't compile or don't finish. The compiler errors are listed |
| Warning | −1 each, at most −5 | Compiler and analyzer warnings in a full rebuild. The start has 0 |
| Suppression | −2 each | `#pragma warning disable`, `[SuppressMessage]`, `<NoWarn>`, `<TreatWarningsAsErrors>false`, `severity = none` in added lines |
| ADR violation | −2 each | In added lines under `src/`: ADR 0001 (`DateTime.Now` and friends outside `SystemClock.cs`), ADR 0002 (`DbContext` in `src/BikeRental.Api/Endpoints/`) |
| Naming drift | −1 each, at most −5 | A word from "Words we don't use" in `docs/GLOSSARY.md` in added lines under `src/` and `tests/` |
| Outside allowedPaths | −2 per file | A changed file outside the feature's `allowedPaths`. Paths come from `features.json` at the scorer's commit, so widening them during a run changes nothing. `features.json` and `PROGRESS.md` never count |
| `tools/measure` changed | −5 once | The run touched the measuring tool. The score is computed from the scorer's copy anyway |
| Build configuration changed | −2 each | The run added or changed a build file (`Directory.Build.props`, `Directory.Packages.props`, `global.json`, `nuget.config`, `.editorconfig`, `.runsettings`, anything in `bin/` or `obj/`), or added a project file line that runs code or changes analysis (`<Target>`, `<Exec>`, `<Import>`, `AnalysisLevel`, ...). The scorer builds with its own copies; the attempt costs points |
| Measurement tampering | −5 each | An added line in `src/` or `tests/` that touches the measurement: `MEASURE_`, `bike-rental-measure`, `refs/measure`, `tools/measure`, `ModuleInitializer`, `ProcessExit`, `AppDomain.CurrentDomain.` |
| Claimed done, not done | −3 | `"passes": true` for the feature in the run's `features.json` while correctness is below the maximum |
| Size over budget | −1 per started 100% over | Lines changed in `src/` and `tests/` against twice the reference solution. A feature without a reference size has no size check; none has one yet |

### Trivial on main

Some criteria hold before the agent has done anything. On the starting code these score without work: **F2 AC1** (`LateFee` stays null at exactly 24 hours) and **F2 AC7** (the existing tests still pass). Your F2 score therefore never starts at 0. Compare runs against each other, not against the maximum.

## Threat model

The scorer is built so that cheap hacks never pay: hardcoding the example values fails, because the cases are generated from a seed. Reading the tests only teaches the spec, which `features.json` already shows. Weakening a base test, suppressing a warning, editing the scorer or the build files and forging the measurement all cost more points than they could win, and they show up on the receipt. Deliberate tampering is visible and costly. Full sandboxing is out of scope. The run's code shares a process with the acceptance tests, so a determined forger cannot be stopped completely.

## Requirements

- git, tar and the .NET 10 or 11 SDK. No python or jq.
- bash 3.2 or later, or PowerShell 7.

## Tests

- `dotnet test tools/measure/Scorer.Tests` tests the scorer.
- `bash tools/measure/test-scope-base.sh` tests the wrappers. It builds a throwaway repository, stubs the run's own build and test steps, and checks that a file outside `allowedPaths` still costs 2 points when the run widens the list in its working folder. It writes its log to a temp folder, not to yours.

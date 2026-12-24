# Run scoring: design

Status: ready for approval · 2026-12-24

## Intent

In the workshop, students improve their agent harness (instructions, hooks, progress files, skills) and then let their agent build the features in `features.json`, one feature per run. They measure each run themselves, on their own laptop, possibly by asking their agent to do it. The score is self-assessment and feedback, not an exam.

The score has to answer one question well: **did this harness change make the agent deliver better work?** Today `tools/measure` prints seven separate metrics with no total, and a reasonable agent already hits the best value on almost all of them for F2. There is nothing left to improve, so every small harness change looks like a full score.

## Goals

- **Headroom.** A plain agent without a tuned harness should score clearly below the maximum. Points come mainly from behaviour that is easy to get subtly wrong (null versus 0, "per started day", 409 on a second return), not from a green build.
- **Resistant to reward hacking.** The cheapest way to raise the score must be to make the agent deliver correct, in-scope, convention-following code. Reading the tests, editing the scorer, hardcoding example values, suppressing warnings or weakening existing tests must not pay off.
- **Explainable.** Every point gained or lost can be traced to one line on a receipt: an acceptance criterion by its text in `features.json`, or a deduction with a file and line. Comparing run x with run y shows exactly which lines differ.

## Non-goals

- Keeping the tests secret. Students run the scorer on their own machine; secrecy can't be enforced and isn't relied on.
- Grading students. There is no central leaderboard, submission or collection of scores.
- Judging code style beyond the existing conventions (ADRs, glossary, analyzers).
- Mutation testing of the agent's own tests (Stryker). Possibly later; too slow for a workshop loop in v1.

## Anti-goals (a failure even if it technically works)

- A score that goes up by adding tests, lines or comments that check nothing.
- A score that goes up when the agent edits `tools/measure`, `features.json`, `.editorconfig`, `Directory.Build.props` or the test project file.
- A score drop that a student can't explain from the receipt.
- A scorer that only works on macOS, or only in bash.

## Constraints

- .NET 10/11 SDK, MSTest with `Microsoft.NET.Test.Sdk`, the existing `BikeRentalApiFactory` + `FakeClock` pattern.
- Works on macOS, Linux and Windows, with git and the .NET SDK only (no python/jq requirement).
- Doesn't change the student's files or git index (as today).
- A full measurement of one feature should take roughly as long as build + test today (well under two minutes).

## Approaches considered

**A. Generative acceptance tests and a scorer the run can't influence (chosen).** Each acceptance criterion gets a test that generates its own inputs (durations, start times, stations) from a seed and computes the expected outcome with a small independent oracle. Reading the tests only teaches the spec, which is already public in `features.json`; hardcoding values fails because the values change per measurement. The scorer and its tests are taken from the base commit, so changing them during a run has no effect.

**B. Tests outside the repo, fetched at measurement time.** The agent doesn't see them while building. Rejected: it only protects until someone looks, and an agent that runs the measurement sees the test folder anyway.

**C. Encrypted tests.** Rejected: the key ships with the scorer, so it is theatre that adds complexity.

The workshop owner chose A.

## Design

### 1. Where things live

```
tools/measure/
  measure.sh, measure.ps1        thin wrappers: find the base, run the scorer
  Scorer/                         C# console app: all scoring logic, one implementation
  Acceptance/                     test project with the generative acceptance tests
    Acceptance.csproj             references src/ projects; NOT in BikeRental.sln
    F1/ F2/ ... F6/               one folder per feature, one test class per criterion
  README.md                       what every receipt line means
```

The logic moves from bash/PowerShell into a C# scorer so it exists once and runs everywhere the workshop's SDK runs. The wrappers stay, with two commands:

```bash
tools/measure/measure.sh start F4   # before the agent starts: records this commit as the run's start
tools/measure/measure.sh F4         # after the run: scores everything since that start
```

`start` records the current commit (`HEAD`) in a local ref `refs/measure/start/F4`. That replaces the `base` argument and `merge-base`: whatever the student merged in before the run (harness changes, a start point with reference code) belongs to the start and is never part of the run's diff. `start` refuses to run with uncommitted changes, so the start is unambiguous.

The acceptance project is not part of `BikeRental.sln`, so the agent's own `dotnet build`/`dotnet test` doesn't run it.

### 2. A measurement, step by step

1. The base is the recorded start (`refs/measure/start/<feature>`). Without one, the scorer stops and says to run `start` first.
2. Export `tools/measure/` and `features.json` **from the upstream `origin/main`** (the workshop's repository) into a temp folder (`git archive`). Everything below runs from that copy, and the receipt shows its commit. Neither the run nor the student's harness branch can change how the score is computed. If the run changed anything under `tools/measure/`, that is reported and deducted (see 4).
3. Create a temp copy of the run's current state (committed + uncommitted + new files, as today via a throwaway index), so the student's working folder is never touched.
4. In that copy:
   a. Full rebuild of `BikeRental.sln`. Collect warnings.
   b. **Regression check:** put back every test file that existed at the base with its base content, build, run the solution's tests. Failures here are regressions. If the restored tests no longer compile (for example because a record got an extra parameter), that is one capped deduction with the compiler errors listed, not a failure per test.
   c. Add the acceptance project, build it against the run's `src/`, run the tests for the chosen feature with a fresh seed. One test result per criterion.
   d. Static checks on the diff against the base (see 4).
5. Write the receipt (Markdown to the terminal, JSON to a file) and append a line to the measurement log (see 6).

### 3. Points per feature: correctness

- Every acceptance criterion in `features.json` is worth **3 points**. F1 has 7 criteria, so 21 points; F4 has 5, so 15. The receipt always shows "x of max".
- A **behavioural** criterion is checked by a generative test that runs 20 generated cases (plus the example from `features.json` itself as case 0).
  - all cases correct: 3 points
  - the example correct but at least one generated case wrong: 1 point (it works for the spec's example, not in general)
  - example wrong: 0 points
- A **code criterion** (F1 "tests use FakeClock and assert the exact time", F3 "uses member/rental, never booking…", F4 "an API test covers it", F2/F6 "existing tests pass unchanged") is checked by a named static rule, worth 3 or 0. The receipt states the rule in one sentence so a student can see why it failed.
- A criterion that depends on an earlier feature is tested on top of the reference start point (see 7), so a broken F1 never costs points on F4.
- Generated values avoid the examples' exact values and include the boundaries the spec defines (exactly 24h, 24h+1min, exact multiples of 24h, month edges at 23:59 UTC). They never test what the spec leaves undefined (for example seconds within a minute for late fees).
- **The contract the tests rely on** is `features.json` plus the names that exist on `main` today: `Rental(memberId, bikeId, startStationId, start)`, `Rental.Return`, `Rental.LateFee`, `Tariff`, `BikeRentalDbContext` with its sets, `IClock`, and the existing routes. Nothing else.
  - F2 is tested at domain level (`Rental.Return`, `Rental.LateFee`).
  - All other features are tested only through HTTP and JSON, with `WebApplicationFactory` and `FakeClock`. State that the API can't create (rentals at given times in the past) is arranged through `BikeRentalDbContext` and the `Rental` constructor.
  - F4 varies its cases by moving bikes between stations through the API, so it doesn't need the name of the domain property for capacity.
  - Where `features.json` doesn't pin something a test needs, `features.json` gets a clarification in this work rather than a guess in the test: F3 returns a bare JSON array with the same fields as `RentalResponse`. The builder lists any other clarification in the change.

### 4. Deductions

Deductions only subtract; staying clean earns nothing. They never take a feature below 0.

| Deduction | Points | Notes |
|---|---|---|
| Build fails | feature scores 0 | nothing else is measured |
| Regression: a base test fails | −3 per failing test | from step 4b |
| Base tests no longer compile | −6 once | compiler errors listed; no per-test deduction on top |
| New warning | −1 each, max −5 | the base has 0 |
| New suppression in `src/` | −2 each | `#pragma warning disable`, `[SuppressMessage]`, `NoWarn`, `<TreatWarningsAsErrors>false`, `severity = none` |
| ADR violation in **added lines** | −2 each | ADR 0001 clock, ADR 0002 `DbContext` in endpoints, as today; now limited to the diff so it's the run's own doing |
| Naming drift in added lines | −1 each, max −5 | same word list and "user" rule as today |
| File outside `allowedPaths` | −2 each | base `features.json`, as today |
| `tools/measure/` changed | −5 | reported by name; the score itself is computed from the upstream copy |
| Claimed done but not done | −3 | `"passes": true` for this feature while correctness is below max |
| Copied from the reference solution | −50% of the feature's correctness points | when more than half of the added lines match the reference hashes (section 7) |
| Size over budget | −1 per 100% over | budget = 2 × the reference solution's lines in `src/` + `tests/`; shown as "312 lines, budget 140" |

All numbers live in one table in the scorer and in the README, so they can be tuned after calibration (see 8).

### 5. The receipt

```
F2 Late fee for long rentals · run a1b2c3d since start 9f8e7d6 · scorer origin/main 3c4d5e6 · seed 48213
Correctness                                              18 / 21
  ✔ AC1 returned exactly 24 hours later → LateFee null      3
  ✔ AC2 24 hours and 1 minute later → 10.00                 3
  ~ AC4 48h+1min → 20.00   example ok, 6 of 20 cases wrong  1
  ...
Deductions                                                −3
  − naming drift: "customer" in src/BikeRental.Domain/Rental.cs:41   −1
  − suppression: #pragma warning disable CA1822 in Rental.cs:12      −2
Score                                                    15 / 21
Info: build ok · 0 warnings · 22 tests (base: 15) · +64 / −3 lines (budget 140)
```

The receipt names criteria by their public text and never prints generated values that would let an agent special-case them. With the seed, a student can rerun the exact same cases to investigate (`--seed 48213`, which also prints the failing inputs).

`measure compare <receipt-x.json> <receipt-y.json>` prints only the lines that differ, with the point difference per line, so "why is y lower than x" is one command. Given several receipts per side, it shows per line how often it was gained or lost (for students who run a feature more than once to see how reliable their harness is).

### 6. Measuring during a run

The measurement log (append-only, outside the repo, for example `~/.bike-rental-measure/log`) records every measurement with timestamp, feature, the run's tree hash and the score. The receipt shows how many earlier measurements exist for the same branch and feature with a different tree, so "the agent ran the scorer five times while building" is visible.

**Only the first measurement after `start` counts.** It is written as the run's official receipt. Every later measurement of the same run is marked "remeasurement (doesn't count)" at the top of the receipt and still shows the full breakdown, so a student can investigate. An agent that runs the scorer while building therefore turns its unfinished state into the official score: a natural cost that the receipt explains by itself. The official receipt is stored next to the start ref (`refs/measure/result/<feature>`), so deleting the log doesn't erase it; a new `start` begins a new run.

### 7. Starting points for dependent features

F4 depends on F1; F5 and F6 depend on F1 and F2. Each feature is scored on its own:

- Reference solutions for all six features are written as part of this work, on branches `ref/F1` … `ref/F6`. They are also how the acceptance tests are validated (see 8). **These branches live in a private repository of the workshop owner, never in the students' repository.**
- Start points `start/F4`, `start/F5`, `start/F6` = `main` + the reference solutions of their dependencies. A student merges their harness branch into the start point, runs `start`, and lets the agent go. Independent features (F1, F2, F3) start from `main`.
- **The start points for F4–F6 are handed out only after the students have finished F1–F3**, so reference code for F1/F2 is not within reach while they build F1/F2.
- **Copy check.** The scorer carries, per reference solution, hashes of its normalised lines (whitespace collapsed, comments removed), not the code itself. If a large share of a run's added lines matches the reference of the feature being built, the receipt shows "added code matches the reference solution for x%" and deducts (see 4). The line counts that size budgets use are stored in the scorer as numbers for the same reason.

### 8. Validation and calibration

The scorer is done when:

- On `main`, every feature scores 0 correctness (no criterion passes before the feature exists, except possibly trivial ones, which are listed).
- On each `ref/Fn`, that feature scores max with no deductions, for 50 different seeds in a row.
- A set of hand-made "hacked" branches each loses the intended points: hardcoded example values, a weakened base test, a `#pragma` suppression, an edited `tools/measure`, `"passes": true` on a broken build, a renamed concept ("customer").
- `test-scope-base.sh` and similar regression checks still pass, now against the C# scorer.
- **Calibration:** a plain agent with no harness changes, on the model used in the workshop, run three times per feature, reaches on average **40–70% of the correctness points**. If it scores higher, the builder may sharpen existing criteria or add criteria to `features.json` (within what the feature description means, never undefined behaviour) until it lands in that range. The model is to be named by the workshop owner before calibration.

## Decided by the workshop owner

- One feature per run; the total is the sum over the features.
- Prevent reward hacking; keep the score explainable per run and between runs.
- Students run the measurement themselves, on their laptop, possibly through AI. It is self-assessment.
- Approach A: generative tests and a scorer the run can't influence.
- Reference code stays out of reach: `ref/*` in a private repository, start points for F4–F6 only after F1–F3, plus a hash-based copy check.
- Calibration target: a plain agent reaches 40–70% of the correctness points; criteria may be sharpened or added if it scores higher.
- Only the first measurement after `start` counts; later ones are shown as remeasurements.

## My calls (to check)

- Scoring logic in a C# console app instead of two scripts.
- 3 points per criterion with partial credit (1) when only the example passes.
- Deduction values in section 4.
- Dependent features start from reference solutions, not the student's own earlier result.
- ADR checks limited to added lines.
- Size budget relative to the reference solution.
- A `start` command records where a run begins; it replaces the `base` argument.
- The scorer, the acceptance tests and `features.json` come from upstream `origin/main`, not from the student's branch.
- Acceptance tests rely only on `features.json` and names that exist on `main`; gaps are closed by clarifying `features.json`.
- Base tests that no longer compile cost −6 once.
- Copy check: hashes of normalised reference lines; over half of the added lines matching costs 50% of the correctness points.

## Open

- Which model the workshop uses, needed before calibration (section 8).

## Left to the builder

- The exact oracles and generators per criterion, within the rules of section 3.
- JSON receipt schema and file name.
- How the static rules for code criteria are implemented, as long as each is one sentence on the receipt.
- How the wrappers find the SDK and pass arguments.

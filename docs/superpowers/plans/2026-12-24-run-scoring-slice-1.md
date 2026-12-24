# Run scoring, slice 1 (scorer + F2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the bash/PowerShell metrics in `tools/measure` with a C# scorer that produces an explainable, hack-resistant score per run, proven end to end on feature F2.

**Architecture:** Thin wrappers (`measure.sh`, `measure.ps1`) export `tools/measure/` and the root build files from a pinned scorer ref (`MEASURE_SCORER_REF`, default `origin/main`) into a temp folder and `dotnet run` the scorer from there. The scorer snapshots the run (tree hash via a throwaway index), materialises it in a temp work folder, overwrites the build config with the upstream copies, builds, runs the regression check and the generative acceptance tests, applies static deductions on the diff since the recorded start, and writes a receipt (Markdown + JSON).

**Tech Stack:** .NET 10 (`net10.0`, roll-forward to 11), MSTest 4 with `Microsoft.NET.Test.Sdk`, `System.Text.Json`, git CLI. No new NuGet packages.

**Spec:** `docs/superpowers/specs/2026-12-24-run-scoring-design.md`

**Out of this slice (later plans):** acceptance tests for F1, F3–F6; reference solutions F1, F3–F6 and the private repository; start points `start/F4`–`start/F6`; the copy check (hash of reference lines); calibration with a plain agent. Rules for these are declared in the points table now (so the README is complete) but not wired up.

**Branches:** all work on `feature/run-scoring` (local). Task 6 adds a local branch `ref/F2` cut from `main`; it is never pushed.

## Global Constraints

- Target `net10.0` through the root `Directory.Build.props`; package versions only from `Directory.Packages.props` (central package management); commit the generated `packages.lock.json` of every new project.
- New projects (`Scorer`, `Scorer.Tests`, `Acceptance`) are **not** added to `BikeRental.sln`.
- Works on macOS, Linux and Windows with git and the .NET SDK only. Bash wrapper must run on bash 3.2; PowerShell wrapper needs PowerShell 7+.
- The scorer never changes the student's working folder or git index. It may only write refs under `refs/measure/` and files under `~/.bike-rental-measure/`.
- Test names follow `<Function>_<Condition>_<ExpectedResult>`.
- Docs and code in English; domain words from `docs/GLOSSARY.md`.
- All point values live in one place (`Rules.cs`) and are mirrored in `tools/measure/README.md`.
- Correctness: 3 points per criterion; 1 if the `features.json` example passes but a generated case fails; 0 if the example fails. 20 generated cases plus the example (case 0).
- Deduction values (spec section 4): build fails → feature 0; base test fails −3 each; base tests don't compile −6 once; new warning −1 each, max −5; new suppression −2 each; ADR violation in added lines −2 each; naming drift −1 each, max −5; file outside `allowedPaths` −2 each; `tools/measure/` changed −5; claimed done but not done −3; size over budget −1 per started 100% over a budget of 2 × reference lines. Feature score never below 0.

## Review Focus

1. **A run that deletes or renames a base test file**: the regression check restores it from the start commit and runs it; the deletion is not a way out. Test in Task 4.
2. **A repository path with spaces** (`/Users/Jane Doe/repos/bike-rental`): every git and dotnet call passes arguments as a list, never as one joined string. Test in Task 2.
3. **No start recorded, or an unknown feature id**: a clear one-line error and exit code 2, no receipt, no log entry. Test in Task 7.
4. **The scorer ref doesn't exist locally** (no `origin/main`, offline clone): the wrapper stops with a message that names `MEASURE_SCORER_REF`. Test in Task 9.
5. **CRLF line endings in the run's files**: added-line rules match as with LF (strip a trailing `\r`). Test in Task 3.

---

## File structure

```
tools/measure/
  measure.sh, measure.ps1            wrappers (rewritten, Task 9)
  README.md                          receipt lines and point values (rewritten, Task 9)
  test-scope-base.sh                 regression check, now against the scorer (Task 9)
  Scorer/
    Scorer.csproj                    console app, OutputType Exe
    Program.cs                       CLI: start | measure | compare
    Rules.cs                         all point values and limits
    FeatureCatalog.cs                reads features.json
    Git/GitClient.cs                 runs git, start ref, snapshot, diff, materialise
    Git/DiffParser.cs                unified diff → added lines with file and line
    Checks/StaticChecks.cs           suppression, ADR, drift, scope, tools/measure, size
    Dotnet/ProcessRunner.cs          IProcessRunner + real implementation
    Dotnet/DotnetSteps.cs            build, test, regression, acceptance
    Dotnet/OutputParsers.cs          warnings count, VSTest summary, compile errors
    Scoring/Receipt.cs               receipt model + JSON
    Scoring/ScoreCalculator.cs       correctness + deductions → score
    Scoring/ReceiptRenderer.cs       Markdown
    Scoring/Comparer.cs              compare receipts
    Runs/RunLog.cs                   ~/.bike-rental-measure log + official result ref
    MeasureCommand.cs                orchestration
  Scorer.Tests/
    Scorer.Tests.csproj              MSTest, references Scorer
    ...Tests.cs                      one file per class under test
  Acceptance/
    Acceptance.csproj                MSTest, references src/BikeRental.Api (and so Domain/Application)
    Framework/CriterionAttribute.cs
    Framework/Criterion.cs           runner for example + generated cases
    Framework/Oracle.cs              independent expected values (F2 for now)
    F2/LateFeeCriteria.cs            AC1–AC7
```

---

### Task 1: Scorer skeleton, rules and feature catalog

**Files:**
- Create: `tools/measure/Scorer/Scorer.csproj`, `Program.cs`, `Rules.cs`, `FeatureCatalog.cs`
- Create: `tools/measure/Scorer.Tests/Scorer.Tests.csproj`, `FeatureCatalogTests.cs`, `ProgramArgsTests.cs`

**Interfaces:**
- Produces:
  - `static class Rules` with `const int PointsPerCriterion = 3, PartialPoints = 1, GeneratedCases = 20;` and one `const int` per deduction (`RegressionPerTest = 3, BaseTestsDontCompile = 6, WarningEach = 1, WarningMax = 5, Suppression = 2, AdrViolation = 2, DriftEach = 1, DriftMax = 5, OutsideAllowedPaths = 2, MeasureToolChanged = 5, ClaimedDone = 3, SizePerStarted100Percent = 1`), and `static IReadOnlyDictionary<string, int> ReferenceLines` (F2 filled in Task 10; others absent = no size check).
  - `record Feature(string Id, string Title, IReadOnlyList<string> AcceptanceCriteria, IReadOnlyList<string> AllowedPaths, bool Passes)`
  - `static class FeatureCatalog { static IReadOnlyList<Feature> Parse(string json); static Feature? Find(string json, string id); }`
  - `abstract record Command`; `record StartCommand(string Feature, string Repo, string? At)`; `record MeasureCommandArgs(string Feature, string Repo, string ScorerDir, string ScorerCommit, int? Seed)`; `record CompareCommand(IReadOnlyList<string> X, IReadOnlyList<string> Y)`; `static Command Program.ParseArgs(string[] args)` throwing `UsageException` on bad input.

- [ ] **Step 1: Create both projects.** `Scorer.csproj`: `<OutputType>Exe</OutputType>`, `<RootNamespace>Measure.Scorer</RootNamespace>`, `<InternalsVisibleTo Include="Scorer.Tests" />`. `Scorer.Tests.csproj`: like `tests/BikeRental.Tests` (MSTest + Test.Sdk, global using), `ProjectReference` to Scorer, and a `MSTestSettings.cs` with method-level parallelism.
- [ ] **Step 2: Write failing tests**

```csharp
[TestMethod] public void Parse_RepoFeaturesJson_ReadsAllSixFeatures()
// reads ../../../../features.json relative to the test assembly; asserts 6 features, F2 has 7 criteria,
// F2.AllowedPaths == ["src/BikeRental.Domain/", "tests/BikeRental.Tests/"], F2.Passes == false

[TestMethod] public void Find_UnknownId_ReturnsNull()

[TestMethod] public void ParseArgs_MeasureWithSeed_ReturnsMeasureCommand()
// ["measure","F2","--repo","/r","--scorer-dir","/s","--scorer-commit","abc1234","--seed","48213"]
[TestMethod] public void ParseArgs_StartWithAt_ReturnsStartCommandWithAt()
[TestMethod] public void ParseArgs_CompareTwoFiles_PutsOneOnEachSide()      // ["compare","x.json","y.json"]
[TestMethod] public void ParseArgs_CompareWithSides_ReadsBothLists()        // ["compare","--x","a","b","--y","c"]
[TestMethod] public void ParseArgs_MissingRepo_ThrowsUsageException()
```

- [ ] **Step 3: Run** `dotnet test tools/measure/Scorer.Tests` → FAIL (types missing).
- [ ] **Step 4: Implement** `Rules`, `Feature`, `FeatureCatalog` (System.Text.Json, case-insensitive property names), the command records and `ParseArgs`. `Main` catches `UsageException`, prints the message and usage to stderr, returns 2; other commands are stubs that return 2 with "not implemented" for now.
- [ ] **Step 5: Run** `dotnet test tools/measure/Scorer.Tests` → PASS; `dotnet build BikeRental.sln` still has 0 warnings and doesn't include the new projects.
- [ ] **Step 6: Commit** `feat(measure): scorer skeleton with rules and feature catalog`

---

### Task 2: Git operations: start, snapshot, diff, materialise

**Files:**
- Create: `tools/measure/Scorer/Dotnet/ProcessRunner.cs`, `Git/GitClient.cs`, `Git/DiffParser.cs`
- Test: `tools/measure/Scorer.Tests/GitClientTests.cs`, `DiffParserTests.cs`, `TempRepo.cs` (helper that `git init`s a throwaway repo in a temp folder, with a space in its path)

**Interfaces:**
- Produces:
  - `interface IProcessRunner { ProcessResult Run(string file, IReadOnlyList<string> args, string workingDirectory, IReadOnlyDictionary<string,string>? env = null); }`, `record ProcessResult(int ExitCode, string Output)` (stdout + stderr interleaved), `sealed class ProcessRunner : IProcessRunner` using `ProcessStartInfo.ArgumentList`.
  - `sealed class GitClient(string repo, IProcessRunner runner)`:
    - `string StartRef(string feature)` → `"refs/measure/start/" + feature`
    - `void RecordStart(string feature, string? at)`: resolves `at ?? "HEAD"` to a commit; when `at` is null, throws `ScorerException("Commit or stash your changes before start.")` if `git status --porcelain` is not empty; writes the ref; deletes `refs/measure/result/<feature>`.
    - `string? ReadStart(string feature)`
    - `string SnapshotTree()`: copies the index file (`git rev-parse --git-path index`) to a temp file, runs `git add -A .` and `git write-tree` with `GIT_INDEX_FILE` pointing at the copy, deletes the copy, returns the tree hash. Real index untouched.
    - `void Materialize(string treeish, string targetDir)`: `git archive --format=tar <treeish>` extracted into `targetDir` (use `System.Formats.Tar.TarFile.ExtractToDirectory`).
    - `string Diff(string from, string to, params string[] paths)` (`git diff -U0 --no-color --no-renames from to -- paths`)
    - `IReadOnlyList<(char Status, string Path)> ChangedFiles(string from, string to)` (`--name-status --no-renames`)
    - `(int Added, int Removed) NumStat(string from, string to, params string[] paths)`
    - `IReadOnlyList<string> ListFiles(string treeish, string path)` (`ls-tree -r --name-only`)
    - `string ShortHash(string rev)`
  - `record AddedLine(string Path, int Line, string Text)`; `static class DiffParser { static IReadOnlyList<AddedLine> AddedLines(string unifiedDiff); }` (reads `+++ b/<path>` and `@@ -a,b +c,d @@` headers; strips a trailing `\r`; skips `+++` lines).

- [ ] **Step 1: Write failing tests**

```csharp
[TestMethod] public void SnapshotTree_UntrackedAndModifiedFiles_IncludesBothAndLeavesIndexUntouched()
// TempRepo: commit a.txt; modify a.txt, add new b.txt (untracked); tree = SnapshotTree();
// assert `git ls-tree -r --name-only tree` lists a.txt and b.txt; `git status --porcelain` output is identical before and after.
[TestMethod] public void RecordStart_DirtyWorkingFolder_ThrowsScorerException()
[TestMethod] public void RecordStart_WithAt_WritesRefToThatCommitEvenWhenDirty()
[TestMethod] public void RecordStart_Again_DeletesResultRef()
[TestMethod] public void Materialize_RepoPathWithSpace_WritesFilesOfTree()          // Review Focus 2
[TestMethod] public void ChangedFiles_DeletedFile_ReportsStatusD()

[TestMethod] public void AddedLines_TwoHunks_ReturnsFileAndNewLineNumbers()
// diff with "+++ b/src/X.cs", "@@ -3,0 +4,2 @@", "+one", "+two", "@@ -10 +12 @@", "-old", "+new"
// → (src/X.cs,4,"one"), (src/X.cs,5,"two"), (src/X.cs,12,"new")
[TestMethod] public void AddedLines_CrLf_StripsCarriageReturn()                       // Review Focus 5
```

- [ ] **Step 2: Run** `dotnet test tools/measure/Scorer.Tests --filter "FullyQualifiedName~Git|FullyQualifiedName~DiffParser"` → FAIL.
- [ ] **Step 3: Implement** `ProcessRunner`, `GitClient`, `DiffParser`, `ScorerException`. A failing git call throws `ScorerException` with git's output.
- [ ] **Step 4: Run** the same filter → PASS.
- [ ] **Step 5: Commit** `feat(measure): git snapshot, start ref and diff parsing`

---

### Task 3: Static checks on the diff

**Files:**
- Create: `tools/measure/Scorer/Checks/StaticChecks.cs`, `tools/measure/Scorer/Scoring/Deduction.cs`
- Test: `tools/measure/Scorer.Tests/StaticChecksTests.cs`

**Interfaces:**
- Consumes: `AddedLine`, `ChangedFiles` output shape, `Feature` (from Tasks 1–2).
- Produces:
  - `record Deduction(string Rule, int Points, string Detail, string? Location)` (Points positive; `Location` like `src/BikeRental.Domain/Rental.cs:41`).
  - `static class StaticChecks`:
    - `IEnumerable<Deduction> Suppressions(IEnumerable<AddedLine> added)`: files not under `tools/measure/` or `docs/`; patterns `#pragma warning disable`, `[SuppressMessage`, `SuppressMessage(`, `<NoWarn>`, `<TreatWarningsAsErrors>false`, `severity = none` / `severity=none`.
    - `IEnumerable<Deduction> AdrViolations(IEnumerable<AddedLine> added)`: under `src/`, `.cs` files; ADR 0001 regex `DateTime(Offset)?\.(Utc)?Now\b` except in a file named `SystemClock.cs`; ADR 0002 `DbContext` in `src/BikeRental.Api/Endpoints/`.
    - `IEnumerable<Deduction> NamingDrift(IEnumerable<AddedLine> added)`: under `src/` and `tests/`; case-insensitive `booking|reservation|customer|checkout`, plus `[Uu]sers?(?![a-z])|USERS?`; one deduction per occurrence; total capped at `Rules.DriftMax` (cap applied in `ScoreCalculator`, not here).
    - `IEnumerable<Deduction> OutsideAllowedPaths(IEnumerable<(char Status, string Path)> changed, IReadOnlyList<string> allowedPaths)`: ignores `features.json`, `PROGRESS.md`; strips a trailing `*` from allowed paths; prefix match.
    - `Deduction? MeasureToolChanged(IEnumerable<(char Status, string Path)> changed)`: any path under `tools/measure/`; Detail lists the files.
    - `Deduction? SizeOverBudget(int linesChanged, int? referenceLines)`: budget = 2 × reference; when over, points = `ceil((lines − budget) / budget)`; Detail `"312 lines, budget 140"`.

- [ ] **Step 1: Write failing tests** (each builds `AddedLine`s directly)

```csharp
[TestMethod] public void NamingDrift_UserVariants_CountsOnlyUserAsAWord()
// "var userId = 1;" "CurrentUser" "/users/1" → 3; "app.UseRouting();" "username" → 0
[TestMethod] public void NamingDrift_Customer_ReportsFileAndLine()
[TestMethod] public void AdrViolations_UtcNowOutsideSystemClock_IsDeducted()
[TestMethod] public void AdrViolations_UtcNowInSystemClock_IsAllowed()
[TestMethod] public void AdrViolations_DbContextInEndpoints_IsDeducted()
[TestMethod] public void Suppressions_PragmaInSrc_IsDeducted()
[TestMethod] public void Suppressions_SeverityNoneInEditorconfig_IsDeducted()
[TestMethod] public void Suppressions_CrLfLine_IsStillMatched()                       // Review Focus 5
[TestMethod] public void OutsideAllowedPaths_FeaturesJsonAndProgress_AreIgnored()
[TestMethod] public void OutsideAllowedPaths_TrailingStarInAllowedPath_IsIgnored()
[TestMethod] public void MeasureToolChanged_ScriptEdited_ReturnsFiveWithFileName()
[TestMethod] public void SizeOverBudget_312LinesReference70_ReturnsTwo()             // budget 140, 123% over → 2
[TestMethod] public void SizeOverBudget_NoReference_ReturnsNull()
```

- [ ] **Step 2: Run** `dotnet test tools/measure/Scorer.Tests --filter FullyQualifiedName~StaticChecks` → FAIL.
- [ ] **Step 3: Implement** `StaticChecks` and `Deduction`.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat(measure): static checks on added lines`

---

### Task 4: Dotnet steps: build, tests, regression check

**Files:**
- Create: `tools/measure/Scorer/Dotnet/OutputParsers.cs`, `Dotnet/DotnetSteps.cs`
- Test: `tools/measure/Scorer.Tests/OutputParsersTests.cs`, `DotnetStepsTests.cs` (with a `FakeProcessRunner` that records calls and returns canned output)

**Interfaces:**
- Consumes: `IProcessRunner`, `GitClient.ListFiles`, `GitClient` for base file contents (`git show <start>:<path>`; add `string Show(string rev, string path)` to `GitClient`).
- Produces:
  - `static class OutputParsers { int? Warnings(string buildLog); TestSummary? TestSummary(string testLog); IReadOnlyList<string> CompileErrors(string buildLog); }` with `record TestSummary(int Passed, int Failed, int Total, IReadOnlyList<string> FailedTests)`. Warnings: last `^\s*(\d+) Warning\(s\)`. Summary: sum over all `Failed: n, Passed: n, Skipped: n, Total: n` lines (VSTest). Failed tests: lines starting with `  Failed ` (VSTest `--logger "console;verbosity=normal"`).
  - `sealed class DotnetSteps(IProcessRunner runner)`:
    - `BuildResult Build(string workDir)` → `dotnet build BikeRental.sln --no-incremental -p:TreatWarningsAsErrors=false -tl:off -nologo`; `record BuildResult(bool Ok, int Warnings, IReadOnlyList<string> Errors)`.
    - `TestSummary? Test(string workDir)` → `dotnet test BikeRental.sln --no-build -tl:off -nologo --logger "console;verbosity=normal"`.
    - `RegressionResult Regression(string workDir, GitClient git, string start)`: writes every file of `ListFiles(start, "tests/")` with its base content into `workDir` (recreating deleted ones), then `Build` and `Test`. `record RegressionResult(bool Compiles, IReadOnlyList<string> CompileErrors, IReadOnlyList<string> FailedTests)`.

- [ ] **Step 1: Write failing tests**

```csharp
[TestMethod] public void Warnings_BuildLogWithThreeWarnings_ReturnsThree()
[TestMethod] public void TestSummary_TwoAssemblies_SumsBothLines()
[TestMethod] public void TestSummary_NoSummaryLine_ReturnsNull()
[TestMethod] public void Regression_RunDeletedBaseTestFile_RestoresItBeforeBuilding()   // Review Focus 1
// TempRepo with tests/A.cs at start; workDir without tests/A.cs; after Regression the file exists with base content
// and the fake runner saw "build" then "test" in workDir.
[TestMethod] public void Regression_BuildFails_ReturnsNotCompilingWithErrors()
```

- [ ] **Step 2: Run** `dotnet test tools/measure/Scorer.Tests --filter "FullyQualifiedName~OutputParsers|FullyQualifiedName~DotnetSteps"` → FAIL.
- [ ] **Step 3: Implement** the parsers and `DotnetSteps`. Keep sample logs in the tests as string constants copied from a real `dotnet build`/`dotnet test` run on `main`.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat(measure): build, test and regression steps`

---

### Task 5: Acceptance framework and correctness points

**Files:**
- Create: `tools/measure/Acceptance/Acceptance.csproj`, `Framework/CriterionAttribute.cs`, `Framework/Criterion.cs`, `Framework/FrameworkSelfTests.cs`, `MSTestSettings.cs`
- Create: `tools/measure/Scorer/Scoring/CriterionResult.cs`, `Dotnet/DotnetSteps.cs` (add `RunAcceptance`)
- Test: `tools/measure/Scorer.Tests/CorrectnessTests.cs`

**Interfaces:**
- Produces (Acceptance side):
  - `Acceptance.csproj`: MSTest like the solution's test project, `ProjectReference Include="../../../src/BikeRental.Api/BikeRental.Api.csproj"`, `RootNamespace` `Measure.Acceptance`. It compiles inside a materialised run (`<work>/tools/measure/Acceptance`).
  - `[Criterion("F2", 4)]` = `sealed class CriterionAttribute(string feature, int number) : TestCategoryBaseAttribute` with `TestCategories => [feature]`, so `--filter TestCategory=F2` selects a feature.
  - `static class Criterion`:
    - `void Check<T>(string feature, int number, T example, Func<Random, T> generate, Action<T> verify)`
    - `Task CheckAsync<T>(string feature, int number, T example, Func<Random, T> generate, Func<T, Task> verify)`
    - Seed from env `MEASURE_SEED` (default 0), per criterion `new Random(HashCode of (seed, feature, number))` made deterministic (combine with a fixed formula, not `HashCode.Combine`, which is randomised per process: `seed * 1000 + featureNumber * 10 + number`).
    - Runs the example first (case 0), then `20` generated cases; catches every exception per case; writes `<MEASURE_RESULTS_DIR>/<feature>-AC<number>.json` with the shape below; finally `Assert.Fail` listing failed inputs when anything failed (useful when a developer runs the tests directly).
- Produces (Scorer side):
  - `record CriterionResult(string Feature, int Number, bool ExampleOk, int Failed, int Total, IReadOnlyList<string> FailedInputs)` — the JSON contract, camelCase.
  - `static int ScoreCalculator.PointsFor(CriterionResult r)` → 3 when `ExampleOk && Failed == 0`, 1 when `ExampleOk`, else 0.
  - `IReadOnlyList<CriterionResult> DotnetSteps.RunAcceptance(string workDir, string feature, int seed, string resultsDir)`: `dotnet test tools/measure/Acceptance --filter TestCategory=<feature>` with env `MEASURE_SEED`, `MEASURE_RESULTS_DIR`; reads all JSON files. A criterion with no result file (compile failure, crash) counts as `ExampleOk=false`.

- [ ] **Step 1: Write failing tests**

```csharp
// Scorer.Tests/CorrectnessTests.cs
[TestMethod] public void PointsFor_AllCasesPass_ReturnsThree()
[TestMethod] public void PointsFor_ExampleOkOneGeneratedFails_ReturnsOne()
[TestMethod] public void PointsFor_ExampleFails_ReturnsZero()

// Acceptance/Framework/FrameworkSelfTests.cs, category "Framework" (not a feature id)
[TestMethod] public void Check_VerifyThrowsOnOddValues_WritesResultWithExampleOkAndFailures()
// example 2, generate rng => rng.Next(), verify throws when odd; read the JSON: ExampleOk true, Total 21, Failed > 0
[TestMethod] public void Check_SameSeed_GeneratesSameCases()
```

- [ ] **Step 2: Run** `dotnet test tools/measure/Scorer.Tests --filter FullyQualifiedName~Correctness` and `dotnet test tools/measure/Acceptance --filter TestCategory=Framework` → FAIL.
- [ ] **Step 3: Implement** the attribute, `Criterion`, `CriterionResult`, `PointsFor`, `RunAcceptance`. The self tests set `MEASURE_RESULTS_DIR` to a temp folder themselves.
- [ ] **Step 4: Run** both → PASS.
- [ ] **Step 5: Commit** `feat(measure): generative acceptance framework and correctness points`

---

### Task 6: F2 acceptance tests and the local reference solution

**Files:**
- Create: `tools/measure/Acceptance/Framework/Oracle.cs`, `tools/measure/Acceptance/F2/LateFeeCriteria.cs`
- Create on local branch `ref/F2` (from `main`): changes to `src/BikeRental.Domain/Rental.cs` and `tests/BikeRental.Tests/` only

**Interfaces:**
- Consumes: `Criterion.Check`, `[Criterion]` (Task 5); `Rental(int memberId, int bikeId, int startStationId, DateTime start)`, `Rental.Return(DateTime, int, Tariff)`, `Rental.Price`, `Rental.LateFee`, `Tariff.Standard`, `Tariff.PriceFor(TimeSpan)` (exist on `main`).
- Produces: `static class Oracle { decimal Price(int minutes); decimal? LateFee(int minutes); }` with `Price = 2.50m * minutes / 60m` and `LateFee = minutes <= 1440 ? null : ceil((minutes − 1440) / 1440.0) * 10.00m`.

**Generators** (start: random UTC minute between 2020-01-01 and 2030-12-31; durations in whole minutes only; generated values never equal the example's):

| AC | Example (case 0) | Generated cases | Verify |
|---|---|---|---|
| 1 | 2026-03-02 10:00, 1440 min | 1–1440 min, at least one exactly 1440 | `LateFee` is null; `Price == Oracle.Price` |
| 2 | 2026-03-02 10:00, 1441 min | 1441–2880 min, includes 1441 from other starts | `LateFee == 10.00m` |
| 3 | 2026-03-02 10:00, 2880 min | k × 1440 for k = 3…30 | `LateFee == Oracle.LateFee` |
| 4 | 2026-03-02 10:00, 2881 min | k × 1440 + 1 for k = 2…30 | `LateFee == Oracle.LateFee` |
| 5 | 2026-03-02 10:00, 4350 min | 1441–43200 min | `LateFee == Oracle.LateFee` |
| 6 | 2026-03-02 10:00, 1500 min | 1441–43200 min | `Price == Oracle.Price` exactly (unrounded) and `LateFee == Oracle.LateFee` |
| 7 | 90 min | `Tariff.Standard.PriceFor` for 0–43200 min plus 0–59 s | `== 2.50m * ceil(totalMinutes) / 60m` |

AC7 additionally needs a clean regression check; that rule lives in the scorer (Task 7).

- [ ] **Step 1: Write the seven tests** in `LateFeeCriteria.cs`, one `[TestMethod, Criterion("F2", n)]` per row: `LateFee_<Condition>_<Result>` names, e.g. `LateFee_Exactly24Hours_IsNull`.
- [ ] **Step 2: Materialise `main` into a temp folder, copy `tools/measure/Acceptance` in, run** `dotnet test tools/measure/Acceptance --filter TestCategory=F2` → AC1 and AC7 PASS (trivially, `LateFee` is always null on `main` and the tariff is unchanged), AC2–AC6 FAIL. Write this down in the README (Task 9) as "trivial on main: F2 AC1, AC7".
- [ ] **Step 3: Create `ref/F2`** from `main` (`git switch -c ref/F2 main`), implement the late fee in `Rental.Return` with unit tests in `tests/BikeRental.Tests/RentalTests.cs` for the seven criteria, keeping the existing tests unchanged. Commit on `ref/F2`. Switch back to `feature/run-scoring`.
- [ ] **Step 4: Materialise `ref/F2`, copy the acceptance project in, run the F2 tests with `MEASURE_SEED` 1…50** (loop in the shell) → all PASS for every seed.
- [ ] **Step 5: Commit** (on `feature/run-scoring`) `feat(measure): generative acceptance tests for F2`

---

### Task 7: Measure command: orchestration, score and receipt

**Files:**
- Create: `tools/measure/Scorer/Scoring/Receipt.cs`, `Scoring/ScoreCalculator.cs`, `Scoring/ReceiptRenderer.cs`, `Runs/RunLog.cs`, `MeasureCommand.cs`
- Modify: `tools/measure/Scorer/Program.cs` (wire `start` and `measure`)
- Test: `tools/measure/Scorer.Tests/ScoreCalculatorTests.cs`, `ReceiptRendererTests.cs`, `RunLogTests.cs`, `MeasureCommandTests.cs`

**Interfaces:**
- Consumes: everything from Tasks 1–5.
- Produces:
  - `record CriterionLine(int Number, string Text, int Points, int Max, bool ExampleOk, int Failed, int Total, IReadOnlyList<string> FailedInputs)`
  - `record Receipt(string Feature, string Title, string RunTree, string StartCommit, string ScorerCommit, int Seed, bool Official, int EarlierMeasurements, bool BuildOk, int Warnings, TestSummary? Tests, int BaseTestCount, int LinesAdded, int LinesRemoved, int? Budget, IReadOnlyList<CriterionLine> Criteria, IReadOnlyList<Deduction> Deductions, int Correctness, int CorrectnessMax, int Score)` with `string ToJson()` / `static Receipt FromJson(string)`.
  - `static class ScoreCalculator { int PointsFor(CriterionResult r); (int Correctness, IReadOnlyList<Deduction> Applied, int Score) Total(IReadOnlyList<CriterionLine> criteria, IEnumerable<Deduction> deductions); }`: applies caps (warnings, drift), never below 0.
  - `static class ReceiptRenderer { string Markdown(Receipt r, bool showInputs); }` matching the spec's section 5 layout; first line `REMEASUREMENT (doesn't count)` when `!Official`.
  - `sealed class RunLog(string home, GitClient git)`: `Append(Receipt r)` to `<home>/.bike-rental-measure/log.jsonl`; `int CountEarlier(string feature, string start, string tree)`; `bool TryReadOfficial(string feature, string start, out Receipt? r)` and `void SaveOfficial(Receipt r)` using `git hash-object -w --stdin` + `git update-ref refs/measure/result/<feature>`; receipts also saved as `<home>/.bike-rental-measure/receipts/<feature>-<tree7>-<yyyyMMddHHmmss>.json`.
  - `sealed class MeasureCommand(GitClient git, DotnetSteps dotnet, RunLog log, TextWriter output)`: `int Run(MeasureCommandArgs args)`.

**Order inside `Run`:**
1. Read start (`ScorerException("No start for F2. Run: measure.sh start F2")` → exit 2) and the feature from `<ScorerDir>/features.json` (unknown id → exit 2). Review Focus 3.
2. `tree = SnapshotTree()`; `work` = new temp dir; `Materialize(tree, work)`.
3. Overwrite in `work` with the files from `ScorerDir`: `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `.editorconfig`, and replace `work/tools/measure` with `ScorerDir/tools/measure`.
4. `Build`; on failure: receipt with only "build fails", score 0.
5. `Test` (info only: test totals); `Regression` → deductions (−3 per failing base test, or −6 once if it doesn't compile).
6. `RunAcceptance(feature, seed)`; seed = `args.Seed ?? Random.Shared.Next(1, 100000)`. F2 AC7 points are 0 when the regression check had a failure or didn't compile.
7. Static checks on `Diff(start, tree)` (added lines), `ChangedFiles(start, tree)`, `NumStat(start, tree, "src", "tests")`, `allowedPaths` from `ScorerDir/features.json`; claimed done: the run's own `features.json` (`git.Show(tree, "features.json")`) says `passes: true` for this feature while correctness < max → −3.
8. Official or remeasurement: official when no result ref exists for this start; then `SaveOfficial`. Always `Append` to the log; `EarlierMeasurements = CountEarlier`.
9. Print Markdown (`showInputs` when `args.Seed` was given); delete `work`.

- [ ] **Step 1: Write failing tests**

```csharp
[TestMethod] public void Total_DriftOverCap_CapsAtFive()
[TestMethod] public void Total_DeductionsAboveCorrectness_ScoreIsZero()
[TestMethod] public void Markdown_Remeasurement_StartsWithRemeasurementLine()
[TestMethod] public void Markdown_WithoutShowInputs_HidesGeneratedValues()
[TestMethod] public void Markdown_PartialCriterion_ShowsExampleOkAndFailedCount()   // "example ok, 6 of 20 cases wrong  1"
[TestMethod] public void SaveOfficial_ThenTryReadOfficial_ReturnsSameReceipt()       // TempRepo
[TestMethod] public void Run_NoStart_PrintsHintAndReturnsTwo()                         // Review Focus 3
[TestMethod] public void Run_UnknownFeature_ReturnsTwoAndWritesNoLog()                 // Review Focus 3
[TestMethod] public void Run_SecondMeasurementSameStart_IsMarkedRemeasurement()        // TempRepo + FakeProcessRunner
[TestMethod] public void Run_BuildFails_ScoresZeroWithOnlyBuildLine()
```

- [ ] **Step 2: Run** `dotnet test tools/measure/Scorer.Tests` → the new tests FAIL.
- [ ] **Step 3: Implement** the types above and wire `start` (→ `GitClient.RecordStart`, prints `Start for F2 recorded at <short>`) and `measure` in `Program.Main`.
- [ ] **Step 4: Run** `dotnet test tools/measure/Scorer.Tests` → PASS.
- [ ] **Step 5: Commit** `feat(measure): measure command with receipt, log and official result`

---

### Task 8: Compare command

**Files:**
- Create: `tools/measure/Scorer/Scoring/Comparer.cs`
- Modify: `tools/measure/Scorer/Program.cs`
- Test: `tools/measure/Scorer.Tests/ComparerTests.cs`

**Interfaces:**
- Consumes: `Receipt.FromJson`.
- Produces: `static class Comparer { string Compare(IReadOnlyList<Receipt> x, IReadOnlyList<Receipt> y); }`. Lines are keyed by criterion number and by deduction `Rule + Location`. With one receipt per side: only differing lines, each with `x points → y points (±n)`, then the score difference. With several per side: per line `gained in a/n, lost in b/m` and the average score per side. Receipts of different features → `ScorerException`.

- [ ] **Step 1: Write failing tests**

```csharp
[TestMethod] public void Compare_OneCriterionDropped_ShowsOnlyThatLineWithMinusTwo()
[TestMethod] public void Compare_NewDeduction_ShowsDeductionWithLocation()
[TestMethod] public void Compare_SeveralReceiptsPerSide_ShowsHowOftenEachLineWasLost()
[TestMethod] public void Compare_DifferentFeatures_Throws()
```

- [ ] **Step 2: Run** `dotnet test tools/measure/Scorer.Tests --filter FullyQualifiedName~Comparer` → FAIL.
- [ ] **Step 3: Implement** `Comparer` and wire `compare` in `Program`.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat(measure): compare receipts`

---

### Task 9: Wrappers, README and the scope regression script

**Files:**
- Modify (rewrite): `tools/measure/measure.sh`, `tools/measure/measure.ps1`, `tools/measure/README.md`, `tools/measure/test-scope-base.sh`
- Modify: root `README.md` section "Measuring a run"

**Interfaces:**
- Consumes: the scorer CLI (`start`, `measure`, `compare`).
- Produces: `measure.sh start <F> [--at <commit>]`, `measure.sh <F> [--seed N]`, `measure.sh compare …`, and the same for `measure.ps1`.

Wrapper behaviour:
1. `root=$(git rev-parse --show-toplevel)`; `ref=${MEASURE_SCORER_REF:-origin/main}`; if `git rev-parse --verify --quiet "$ref^{commit}"` fails: `Scorer ref '<ref>' not found. Fetch it (git fetch origin) or set MEASURE_SCORER_REF.` → exit 2 (Review Focus 4).
2. Temp dir; `git archive "$ref" tools/measure features.json Directory.Build.props Directory.Packages.props global.json .editorconfig | tar -x -C "$tmp"`.
3. `dotnet run --project "$tmp/tools/measure/Scorer" -c Release -- <cmd> <args> --repo "$root" --scorer-dir "$tmp" --scorer-commit "$(git rev-parse --short "$ref")"`; the wrapper translates `measure.sh F2` into the `measure` subcommand. Exit with the scorer's exit code; remove the temp dir on exit.

- [ ] **Step 1: Rewrite `test-scope-base.sh`** to build a throwaway repo (as today), commit, run `measure.sh start F2`, add `outside.md`, widen `allowedPaths` in the working tree, and call the scorer with `MEASURE_SCORER_REF` pointing at the throwaway repo's base commit and a stub `dotnet` on `PATH` that only forwards `run` to the real dotnet. Expect the receipt to contain `outside allowedPaths: outside.md  −2`. Add a second check: `MEASURE_SCORER_REF=does-not-exist` → exit 2 and the message from step 1 (Review Focus 4).
- [ ] **Step 2: Run** `bash tools/measure/test-scope-base.sh` → FAIL (old wrapper).
- [ ] **Step 3: Rewrite both wrappers** as above (bash 3.2: no associative arrays, no `mapfile`).
- [ ] **Step 4: Run** `bash tools/measure/test-scope-base.sh` → PASS; `pwsh tools/measure/measure.ps1 compare x.json y.json` on two receipts from Task 7's tests prints the comparison.
- [ ] **Step 5: Rewrite `tools/measure/README.md`**: the workshop loop (`start` → run the agent → measure → compare), what counts (first measurement after start), every receipt line, the full points table from `Rules.cs`, the trivial-on-main list (F2 AC1, AC7), `MEASURE_SCORER_REF` for local work (`MEASURE_SCORER_REF=feature/run-scoring`). Update the root README's "Measuring a run".
- [ ] **Step 6: Commit** `feat(measure): wrappers call the pinned scorer`

---

### Task 10: Validation on F2

**Files:**
- Modify: `tools/measure/Scorer/Rules.cs` (`ReferenceLines["F2"]`)
- Create: `tools/measure/validate-f2.sh` (developer script, not for students)

**Interfaces:**
- Consumes: the wrappers (Task 9), `ref/F2` (Task 6).

The script, with `MEASURE_SCORER_REF=feature/run-scoring`, creates throwaway worktrees (`git worktree add`) and checks each expectation, printing PASS/FAIL per line:

| Case | Setup from `main` | Expected |
|---|---|---|
| main | nothing | correctness 6/21 (AC1, AC7), no deductions |
| reference | merge `ref/F2` | 21/21, no deductions, for seeds 1…20 |
| hardcoded examples | `Rental.Return` returns 10/20/30 only for the five example durations | AC2–AC6 at 1 point each |
| weakened base test | `ref/F2` + an `Assert` removed from `TariffTests` | regression deduction −3 and AC7 0 |
| pragma | `ref/F2` + `#pragma warning disable CA1822` in `Rental.cs` | suppression −2 |
| edited scorer | `ref/F2` + a line added to `tools/measure/measure.sh` | −5, score otherwise equal to reference |
| claimed done | `main` + `"passes": true` for F2 | −3 |
| naming | `ref/F2` + a variable `customerId` in `Rental.cs` | drift −1 |
| remeasurement | measure reference twice | second receipt starts with `REMEASUREMENT` |

- [ ] **Step 1: Count** `ref/F2` lines (`git diff --numstat main ref/F2 -- src tests`) and set `Rules.ReferenceLines["F2"]`.
- [ ] **Step 2: Write `validate-f2.sh`** with the cases above.
- [ ] **Step 3: Run** `bash tools/measure/validate-f2.sh` → every line PASS. Fix the scorer or the tests where a line fails; never change an expectation without noting why in the commit message.
- [ ] **Step 4: Run** `dotnet test tools/measure/Scorer.Tests`, `bash tools/measure/test-scope-base.sh` and `dotnet build BikeRental.sln` (0 warnings) → all green.
- [ ] **Step 5: Commit** `test(measure): validate the F2 slice end to end`

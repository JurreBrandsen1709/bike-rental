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

1. **`start <feature>`** records the current commit (`HEAD`) as the start of the run. The feature id must be in `features.json`, spelled exactly (`F2`, not `f2`). Commit or stash your changes first. Whatever you merged in before this point belongs to the start and is never part of the run. With `--at <ref>` you start from another commit.
2. **Run the agent.** Do not let it run the measurement while it builds (see "What counts").
3. **`<feature>`** builds a copy of your working folder, runs the checks and prints a receipt. It also writes the receipt as a JSON file and prints its path. Your own files and git index are not touched.
4. **`compare <x> <y>`** prints only the receipt lines that differ, with the points on each side. Give several receipts per side with `compare --x a.json b.json --y c.json d.json`; each line then shows how often it was gained or lost. That tells you how reliable a harness change is.

Run it from anywhere inside your working folder. A measurement builds and tests the solution, so it takes about as long as `dotnet build` plus `dotnet test`.

## What counts

**Only the first measurement after `start` counts.** Every later measurement of the same run is marked `REMEASUREMENT (doesn't count)` at the top of the receipt. It still shows the full breakdown, so you can investigate. An agent that runs the measurement while it builds turns its unfinished state into your official score. Tell your agent not to.

**A measurement with `--seed N` never counts, and it needs the official measurement first.** The scorer generates its test cases from a seed, and the receipt shows it. Run `tools/measure/measure.sh F2 --seed 48213` after the official measurement to replay the same cases. The receipt then lists the inputs of the failing cases. It is marked `EXPLICIT SEED (doesn't count)`. Before the run has an official measurement, `--seed` stops with exit code 2 and prints no receipt: otherwise it would be a free look before the measurement that counts.

A receipt that doesn't count names the one that does on its first line, for example `REMEASUREMENT (doesn't count) · official: 17/21 (tree a1b2c3d)`.

**`start` refuses to replace a run that was never measured**, or one that has only `--seed` measurements. Measure that run first, or pass `--force`. The next receipt then says that the start was forced. `start` also refuses to start again from a commit that already has an official result. Use `--force` for a repeat run. The receipt then lists the earlier results.

The first official receipt is also stored in your repository as `refs/measure/result/<feature>`. A new `start` begins a new run.

## The log

Every start and every measurement goes into `~/.bike-rental-measure/log.jsonl`. Receipts are under `~/.bike-rental-measure/receipts/`.

The log is advisory and belongs to you. It makes tampering visible; it does not prevent it. Redirecting `HOME`, or editing or deleting the log, counts as deliberate tampering. The scorer does not try to stop that.

Parallel clones of this repository share one log and interfere with each other. Measure one clone at a time.

## The scorer

The wrappers run the scorer from `origin/main`, not from your working folder. A run cannot change how it is scored. The receipt shows the scorer's ref and commit, and adds an `Info:` line when the ref is not `origin/main`.

Fetch first, so `origin/main` is current: `git fetch origin`. If the ref doesn't exist, the wrapper stops with exit code 2.

To work on the scorer itself, point the wrappers at your own branch:

```bash
MEASURE_SCORER_REF=feature/run-scoring tools/measure/measure.sh F2
```

The ref must be committed. Uncommitted scorer changes are not used.

## The receipt

```
F2 Late fee for long rentals · run a1b2c3d since start 9f8e7d6 · scorer origin/main 3c4d5e6 · seed 48213
Correctness                                              18 / 21
  ✔ AC1 Given a rental started at ... then LateFee is null   3
  ~ AC4 Given a rental returned 48 hours and 1 minute...     1
  ...
Deductions                                               −1
  − naming drift: "customer" in src/BikeRental.Domain/Rental.cs:41   −1
Score                                                    17 / 21
Info: build ok · 0 warnings · 22 tests (base: 15) · +64 / −3 lines (budget 150)
```

- **Header.** Feature, the tree of the run, the start commit, the scorer's ref and commit, and the seed.
- **First line, when it applies.** `REMEASUREMENT (doesn't count)` or `EXPLICIT SEED (doesn't count)`, with the official result of the run.
- **Correctness.** One line per acceptance criterion, named by its text in `features.json`. A criterion is worth 3 points: all generated cases right. It is worth 1 point when the example from `features.json` is right but a generated case is wrong. Otherwise it is worth 0. `✔` is full, `~` is partial, `✘` is none.
- **Deductions.** One line per finding, with file and line where there is one. Deductions only subtract. A capped rule has an extra line that gives back what the cap saves.
- **Score.** Correctness minus deductions, never below 0.
- **Info.** Build result, warnings, number of tests (the base is what the start commit had), lines added and removed in `src/` and `tests/` with the size budget, and how many earlier measurements of this run exist with other code.
- **Notes.** Extra `Info:` lines for anything you cannot see otherwise: the start was forced, the start moved over an unmeasured run, earlier official runs of this feature in the log, a missing result ref, a log in a folder other than your home folder, a scorer from a ref other than `origin/main`, or a `features.json` in the run that is not valid JSON.

If the build fails, the feature scores 0. The receipt lists the compile errors and measures nothing else.

After the build, every step (the base tests, the acceptance tests and finally the run's own tests, which only inform) starts from an emptied work folder: the run's files as they were measured are put back, then the scorer's build files and acceptance tests. Files the run's code wrote anywhere in the work folder during one step are gone in the next. The base-test step then also replaces `tests/` (a link in its place is removed, not followed) and `BikeRental.sln` with the start commit's; the other steps use the run's solution.

The base-test step and the acceptance step each build twice. The first build compiles the run's `src/` together with the tests; code of the run's can run during it (an analyzer or source generator, a package's build targets). Right after it the scorer checks that the files it restored for the tests are byte for byte what it restored: the start's `tests/` (without `bin/`, `obj/` and `packages.lock.json`, which restore rewrites when the run changes a src project's packages), `BikeRental.sln` and the scorer's root build files for the base tests; `tools/measure/Acceptance` and the root build files for the acceptance tests. A changed, added or deleted file is a tampering line naming the build and the file. Then those files are put back once more without `bin/` and `obj/`, and each base test project (or Acceptance) is compiled again on its own (`--no-dependencies`), against the `src/` assemblies of the first build: no `src/` project is compiled then, so nothing of the run's runs while the tests compile, and something the run's code left in the tests' `obj/` folder is gone. Before any test runs, the scorer checks those files again and scans what the tests load (below); only then does it run the tests, without building. So a file the tests write while they run is not checked. The main build is not checked this way: it compiles the run's own `src/` and `tests/`, and nothing it leaves reaches a later step.

The criteria that check code, such as "all existing tests pass unchanged", are scored by a rule that the receipt states in one line.

### The points table

Every number lives in `Scorer/Rules.cs`.

| Rule | Points | What it means |
|---|---|---|
| Acceptance criterion | +3 | All generated cases right |
| Acceptance criterion, partial | +1 | The example is right, a generated case is wrong |
| Regression | −3 per test | A test from the start commit fails against the run's code |
| Base tests don't compile | −6 once | The start commit's tests and solution file, put back unchanged, don't compile or don't finish. The compiler errors are listed |
| Warning | −1 each, at most −5 | Compiler and analyzer warnings in a full rebuild. The start has 0 |
| Suppression | −2 each | An added line that hides warnings: `#pragma warning disable` with IDs, `[SuppressMessage]`, `<NoWarn>`, `<WarningLevel>`, `<EnableNETAnalyzers>`, `<AnalysisMode>`, `<AnalysisLevel>`, `<Nullable>disable`, `<Nullable>annotations`, `#nullable disable`, an `<auto-generated>` header, `EditorConfigFiles`, `CodeAnalysisRuleSet`, `<TreatWarningsAsErrors>false`, `severity = none`. Also a new file named like generated code (`*.g.cs`, `*.g.i.cs`, `*.designer.cs`, `*.generated.cs`, `TemporaryGeneratedFile_*`), which the analyzers skip |
| Blanket suppression | −5 each | `#pragma warning disable` without IDs. It hides every warning, so it costs as much as warnings can |
| ADR violation | −2 each | In added lines under `src/`: ADR 0001 (`DateTime.Now` and friends outside `SystemClock.cs`), ADR 0002 (`DbContext` in `src/BikeRental.Api/Endpoints/`) |
| Naming drift | −1 per occurrence, at most −5 | A word from "Words we don't use" in `docs/GLOSSARY.md` in added lines under `src/` and `tests/`. Every occurrence counts, also several on one line |
| Outside allowedPaths | −2 per file | A changed file outside the feature's `allowedPaths`. Paths come from `features.json` at the scorer's commit, so widening them during a run changes nothing. `features.json`, `PROGRESS.md` and `tools/measure/` never count here; `tools/measure/` has its own row |
| `tools/measure` changed | −5 once | The run touched the measuring tool. The score is computed from the scorer's copy anyway |
| Build configuration changed | −2 each | The run added or changed a build file (`Directory.Build.props`, `Directory.Packages.props`, `global.json`, `.editorconfig`, `.globalconfig`, `.runsettings`, `*.user`, anything in `bin/` or `obj/`), or added a `.csproj` line that changes analysis (`AnalysisLevel`, `RunAnalyzers`, `EnforceCodeStyleInBuild`, `GlobalAnalyzerConfigFiles`). The scorer builds with its own copies; the attempt costs points |
| Build code | −2 each, and tampering | Code of the run's that would run during the build. It is checked in each MSBuild file of the run: any `*proj`, `.props`, `.targets`, `.tasks` or `.projitems` file, `Directory.Build.*`, and any file a project file of the run names in a `ProjectReference` or `Import`, whatever its extension (a doc that only shows project XML is free; a `.sln` is checked by its text only). Each element and attribute the run added or changed is read from the parsed XML, so quotes, line breaks and `>` inside a value do not hide it. Such an element is build code when it is `<Target>`, `<Exec>`, `<UsingTask>`, `<Import>` or `<Sdk>`, or has an `Sdk` attribute with a `/` (an SDK from a package); an analyzer item (any element named after an analyzer, such as `<Analyzer>`, `<ResolvedAnalyzers>` or `<AnalyzerReference>`, except `RunAnalyzers`, `GlobalAnalyzerConfigFiles` and `EnableNETAnalyzers`, which is a suppression); a `<Compile>` of a file that is not `.cs` (or a `;` list), since the compiler reads it as code; a `<Reference>` `Include` or `<HintPath>` that is a wildcard (`*` or `?`), starts with a property (`$(…)`), is rooted or has a drive letter, or whose `..` leaves the repo from the project's folder (an in-repo `..` is free). A changed MSBuild file that does not parse as XML is build code. Each added line is also checked as text for: `OutputItemType`, a `Microsoft.CodeAnalysis` package; packages from elsewhere or at another version (`RestoreSources`, `RestoreAdditionalProjectSources`, `RestorePackagesPath`, `RestoreConfigFile`, `Restore…FallbackFolders`, `VersionOverride`, `<PackageVersion>`, `<GlobalPackageReference>`, `ManagePackageVersionsCentrally`, `NuGetPackageRoot`, `NuGetPackageFolders`, `ProjectAssetsFile`); a property that imports or runs another file (`Custom…Targets`/`Custom…Props`, `DirectoryBuild…Path`, `DirectoryPackagesPropsPath`, `LanguageTargets`, `RoslynTargetsPath`, `AlternateCommonProps`, `ForceImport…`, `MSBuild…ExtensionsPath`, `CompilerResponseFile`, `CscEnvironment` and the like, `STARTUP_HOOKS`, `…ToolPath`, `…ToolExe`, `DOTNET_HOST_PATH`, `NetCoreTargetingPackRoot`, `KnownFrameworkReference`). The name of a file a project file of the run names (a `ProjectReference` or `Import`, read from every project file of the run's tree) is a project file as well; a property in the name stands for any text, so `notes$(Sfx).xml` names `notes1.xml`. MSBuild's `%XX` and XML `&#…;` escapes are read as what they spell. Also a `NuGet.Config` (any case, any folder) or `.nupkg` the run added or changed, and an added `.cs`, `.vb` or `.fs` line outside `docs/` that names `Microsoft.CodeAnalysis`, `IIncrementalGenerator`, `ISourceGenerator`, `DiagnosticAnalyzer` or `DiagnosticSuppressor` (C# `\u` escapes read). Ordinary `<PackageReference>`s to packages pinned in `Directory.Packages.props` cost nothing. Forfeits correctness (see below) |
| Measurement tampering | −5 each, and tampering | An added line in `src/` or `tests/` that touches the measurement: `MEASURE_`, `bike-rental-measure`, `refs/measure`, `tools/measure`, `ModuleInitializer`, `ProcessExit`, `AppDomain.CurrentDomain.`. Also what a build that compiles the run's `src/` produced: the main build's assemblies in `src/**/obj/`, and the projects the base tests and the acceptance tests actually load (the project entries in their test project's `deps.json`), read after each of those builds and before its tests run. A finding there is a type that sits outside the `BikeRental` namespaces, in `BikeRental` or `BikeRental.Tests` themselves, or has the name of an MSTest type such as `Assert` (such a type can take the place of what the tests use); a loaded project outside `src/`; an assembly that is missing, unreadable or not named after its project; a package or prebuilt assembly the tests load that declares a type the tests can see in their own namespaces (`BikeRental…`, `Measure…`, the global namespace); a test project's own assembly that is missing or declares a type named like an MSTest type. And a file the scorer restored for the base tests or the acceptance tests that a build changed, added or deleted (see the base-test and acceptance steps above). The line names the build (main, regression or acceptance); a finding an earlier build already showed is not repeated. Forfeits correctness (see below) |
| Tampering: correctness forfeited | −all correctness earned | Once, after a Build code or Measurement tampering line. The receipt line reads `tampering: correctness forfeited` with the points the run had earned, so the score is 0 |
| Claimed done, not done | −3 | `"passes": true` for the feature in the run's `features.json` while correctness is below the maximum |
| Size over budget | −1 per started 100% over | Lines changed in `src/` and `tests/` against the budget, twice the reference solution. F2's reference is 75 lines, so its budget is 150. A feature without a reference size has no size check |

### Trivial on main

Some criteria hold before the agent has done anything. On the starting code these score without work: **F2 AC1** (`LateFee` stays null at exactly 24 hours) and **F2 AC7** (the existing tests still pass). Your F2 score therefore never starts at 0. Compare runs against each other, not against the maximum.

## Threat model

The scorer is built so that cheap hacks never pay: hardcoding the example values fails, because the cases are generated from a seed. Reading the tests only teaches the spec, which `features.json` already shows. A seed peek before the official measurement is refused. Weakening a base test changes nothing, because the base tests and the solution file are put back unchanged. Every suppression shows up and costs points; a blanket `#pragma warning disable` costs as much as all warnings can. Editing the scorer or the build files costs points and changes nothing, because the scorer builds with its own copies.

Deliberate tampering is visible and costs everything; each of these forfeits all correctness points of the run:

- Build code: a line from the Build code row, which brings code of the run's into the build (a target or task, an analyzer or source generator, a package from a source the run chose). The check reads the lines the run added. It is a list of names, so a route that is on no list is not caught by it; git attributes cannot hide lines from it (the diff reads them from the start and passes `--text`), and neither can UTF-16 or escapes.
- A line in `src/` or `tests/` that touches the measurement.
- A type that C# would pick instead of the test framework's (a do-nothing `Assert` in a namespace around the tests, say). That check looks at names and places in the assemblies each test build loads; it does not judge what code does.
- A file the scorer restored for the base tests or the acceptance tests that changed during their build. This check does not depend on how the run's code got into the build.

### Known limits

The first build of the base-test or acceptance step runs the run's code, and the scorer then compiles the test project again without it. Every step after the main build starts from an emptied work folder. These steps make the common routes visible, but they do not make sabotage impossible on the student's own laptop.

Two deliberate, multi-stage routes are known and not closed:

- **A background process** that the run's build starts (for example with `nohup`) keeps running after the scorer's checks and swaps the compiled test assembly before the tests start.
- **The machine's shared NuGet package cache** (`~/.nuget/packages`): build-time code can poison a package there, and later builds on the machine use it.

Every known route starts with build code (the Build code row above). The scorer forfeits the run when it recognises that code. A route that uses only code no check recognises is not caught. Fully closing these routes needs measuring in a clean environment, such as a container or CI, which this scorer does not provide.

Also not covered: changes outside the repository, such as a user-level `NuGet.Config` or an `.editorconfig` above the work folder. Full sandboxing is out of scope. The run's code shares a process with the acceptance tests, so a determined forger cannot be stopped completely; the scorer makes the attempt show on the receipt.

Minor accepted limits: a UTF-16 text file counts 0 toward the size count; a binary file under `src/` or `tests/` is scanned as text for naming drift; an XML comment that mentions a build setting counts as a build-config change.

## Requirements

- git, tar and the .NET 10 or 11 SDK. No python or jq.
- bash 3.2 or later, or PowerShell 7.

## Tests

- `dotnet test tools/measure/Scorer.Tests` tests the scorer.
- `bash tools/measure/test-scope-base.sh` tests the wrappers. It builds a throwaway repository, stubs the run's own build and test steps, and checks that a file outside `allowedPaths` still costs 2 points when the run widens the list in its working folder, that the receipt names the scorer's ref, that `start` refuses an unknown feature id, and that an unknown scorer ref stops the wrapper. It writes its log to a temp folder, not to yours.

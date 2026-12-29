using System.Text.Json;
using System.Text.RegularExpressions;

namespace Measure.Scorer;

/// <summary>
/// Measures one run: snapshots the student's working folder, builds and tests a copy of it with the scorer's own build files and
/// acceptance tests, applies the static checks to the diff since the start and prints the receipt. Writes nothing to the student's
/// working folder or index; only the log under the home folder and the result ref.
/// </summary>
internal sealed partial class MeasureCommand(GitClient git, DotnetSteps dotnet, RunLog log, TextWriter output, TextWriter error)
{
    private const string DefaultScorerRef = "origin/main";

    [GeneratedRegex(@"\[TestMethod\b")]
    private static partial Regex TestMethodAttribute();

    /// <summary>0 when a receipt was produced; 2 with a message on <c>error</c> (and no receipt, no log entry) when it could not be.</summary>
    public int Run(MeasureCommandArgs args)
    {
        try
        {
            var receipt = Measure(args, out var receiptPath);
            output.Write(ReceiptRenderer.Markdown(receipt, showInputs: args.Seed is not null));
            output.WriteLine("Receipt: " + receiptPath);
            return 0;
        }
        catch (ScorerException ex)
        {
            error.WriteLine(ex.Message);
            return 2;
        }
    }

    private Receipt Measure(MeasureCommandArgs args, out string receiptPath)
    {
        var feature = FeatureCatalog.Find(ReadScorerFile(args.ScorerDir, "features.json"), args.Feature)
            ?? throw new ScorerException($"Unknown feature '{args.Feature}' in the scorer's features.json.");
        var start = git.ReadStart(feature.Id)
            ?? throw new ScorerException($"No start for {feature.Id}. Run: measure.sh start {feature.Id}");
        var loggedStart = log.LatestStart(feature.Id);
        if (loggedStart != start)
        {
            throw new ScorerException(
                $"start ref doesn't match the logged start ({(loggedStart is null ? "none" : Short(loggedStart))}); run measure.sh start {feature.Id}");
        }

        // --seed replays the cases of a measurement to investigate them. Before the official measurement it would be a free peek.
        if (args.Seed is not null && !log.HasOfficial(feature.Id, start))
        {
            throw new ScorerException(
                $"{feature.Id} has no official measurement yet: measure once without --seed first; --seed is for investigating after the official measurement.");
        }

        var seed = args.Seed ?? Random.Shared.Next(1, 100000);
        var tree = git.SnapshotTree();

        var receipt = new Receipt(
            Feature: feature.Id,
            Title: feature.Title,
            RunTree: tree,
            StartCommit: start,
            ScorerCommit: args.ScorerCommit,
            Seed: seed,
            Official: false,
            EarlierMeasurements: log.CountEarlier(feature.Id, tree),
            BuildOk: false,
            Warnings: 0,
            Tests: null,
            BaseTestCount: CountBaseTests(start),
            LinesAdded: 0,
            LinesRemoved: 0,
            Budget: Rules.ReferenceLines.TryGetValue(feature.Id, out var reference) ? 2 * reference : null,
            Criteria: [],
            Deductions: [],
            Correctness: 0,
            CorrectnessMax: feature.AcceptanceCriteria.Count * Rules.PointsPerCriterion,
            Score: 0,
            ScorerRef: args.ScorerRef);
        var (added, removed) = git.NumStat(start, tree, "src", "tests");
        receipt = receipt with { LinesAdded = added, LinesRemoved = removed };

        var temp = TempFolder.Create();
        try
        {
            var work = Path.Combine(temp.Path, "work");
            try
            {
                git.Materialize(tree, work);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new ScorerException("the run's files can't be copied to a work folder: " + ex.Message);
            }

            receipt = BuildAndScore(receipt, feature, start, args.ScorerDir, work, Path.Combine(temp.Path, "results"));
        }
        finally
        {
            // A folder that cannot be removed (a build server still holds a file) must not cost the student a finished measurement.
            if (!temp.TryDelete(out var problem))
            {
                error.WriteLine($"warning: could not delete the temporary folder {temp.Path}: {problem}");
            }
        }

        receipt = WithStatus(receipt, explicitSeed: args.Seed is not null);
        if (receipt.Official)
        {
            log.SaveOfficial(receipt);
        }

        receiptPath = log.Append(receipt);
        return receipt;
    }

    /// <summary>
    /// Only the first measurement of a run counts: none with an explicit seed, and none once the result ref or the log has an official
    /// one for the feature's current run. The notes explain what the student cannot see otherwise.
    /// </summary>
    private Receipt WithStatus(Receipt receipt, bool explicitSeed)
    {
        var (feature, start) = (receipt.Feature, receipt.StartCommit);
        var hasResultRef = log.TryReadOfficial(feature, start, out var stored);
        var loggedOfficial = log.HasOfficialEntry(feature);
        var notes = new List<string>();
        if (log.StartForced(feature))
        {
            notes.Add("start was forced");
        }

        if (log.UnmeasuredPreviousRun(feature) is { } previous)
        {
            notes.Add(
                $"start moved over an unmeasured run (previous start {Short(previous.Start)}, {StartRun.Plural(previous.Measurements, "measurement")})");
        }

        var earlierRuns = log.EarlierOfficialRuns(feature);
        if (earlierRuns.Count > 0)
        {
            var scores = string.Join(", ", earlierRuns.Select(run => $"{run.Score}/{run.Max}"));
            notes.Add($"earlier official {feature} runs in this log: {earlierRuns.Count} (scores {scores})");
        }

        if (!hasResultRef && loggedOfficial)
        {
            notes.Add($"the official result ref ({ResultRefName(feature)}) was missing; the log has an official measurement of this run");
        }

        if (!log.InDefaultHome)
        {
            notes.Add("log: " + log.Folder);
        }

        // Working on the scorer itself legitimately uses another ref; the workshop scores with origin/main.
        if (receipt.ScorerRef is { } scorerRef && scorerRef != DefaultScorerRef)
        {
            notes.Add($"scorer from {scorerRef}, not {DefaultScorerRef}");
        }

        var official = !explicitSeed && !hasResultRef && !loggedOfficial;
        return receipt with
        {
            Official = official,
            ExplicitSeed = explicitSeed,
            Notes = [.. receipt.Notes ?? [], .. notes],
            OfficialResult = official ? null
                : stored is not null ? new OfficialResult(stored.Score, stored.CorrectnessMax, stored.RunTree)
                : log.CurrentOfficial(feature),
        };
    }

    private Receipt BuildAndScore(Receipt receipt, Feature feature, string start, string scorerDir, string work, string resultsDir)
    {
        // The work folder gets the scorer's build files and acceptance tests, never the run's.
        WorkFolder.Prepare(scorerDir, work);
        var build = dotnet.Build(work);
        if (!build.Ok)
        {
            var criteria = feature.AcceptanceCriteria.Select((text, i) => ScoreCalculator.NotMeasured(i + 1, text)).ToList();
            var errors = ScoreCalculator.BuildFails([.. build.Errors.Select(e => Relative(e, work))]);
            return receipt with { Warnings = build.Warnings, Criteria = criteria, Deductions = errors, Correctness = 0, Score = 0 };
        }

        // Before anything else wipes obj/: the types the run's src declares, read from what was just built. The regression and
        // acceptance builds compile the run's src again (a build can differ from the last), so each of them scans what its tests load.
        // The source check (R59) runs after those two builds only: the main build compiles the run's own src and tests, which the run may
        // change as it likes, and nothing it leaves behind reaches a later step (the work folder is restored from the snapshot first).
        // What a compiler extension could do to the main build's warnings without writing a file (a DiagnosticSuppressor) no file check
        // sees either; wiring one in is BuildCode (R58).
        var foreignTypes = AssemblyScan.ForeignTypes(work);

        // From here on every step executes the run's code in the work folder, and that code could rewrite src/, tests/, build files or
        // the acceptance tests. So each step starts again from the snapshot with the scorer's files, and the run's own tests, which only
        // inform, run last.
        WorkFolder.Restore(git, receipt.RunTree, scorerDir, work);
        var regression = dotnet.Regression(work, git, start);
        regression = regression with { CompileErrors = [.. regression.CompileErrors.Select(e => Relative(e, work))] };
        var regressionClean = ScoreCalculator.IsClean(regression);

        var expected = Enumerable.Range(1, feature.AcceptanceCriteria.Count).ToList();
        WorkFolder.Restore(git, receipt.RunTree, scorerDir, work);
        var acceptance = dotnet.RunAcceptance(work, feature.Id, receipt.Seed, resultsDir, expected);
        var results = acceptance.Results;
        WorkFolder.Restore(git, receipt.RunTree, scorerDir, work);
        var tests = dotnet.Test(work);
        var lines = results
            .Where(result => result.Number >= 1 && result.Number <= feature.AcceptanceCriteria.Count)
            .Select(result => ScoreCalculator.Line(feature.AcceptanceCriteria[result.Number - 1], result, regressionClean))
            .ToList();

        var deductions = new List<Deduction>(ScoreCalculator.Regression(regression));
        if (ScoreCalculator.Warnings(build.Warnings) is { } warnings)
        {
            deductions.Add(warnings);
        }

        deductions.AddRange(StaticDeductions(feature, start, receipt.RunTree, receipt.LinesAdded + receipt.LinesRemoved));
        deductions.AddRange(AssemblyScan.Deductions([.. foreignTypes, .. regression.Tampering ?? [], .. acceptance.Tampering]));
        var (claims, claimProblem) = ClaimsDone(receipt.RunTree, feature.Id);
        var claimed = ScoreCalculator.ClaimedDone(claims, lines.Sum(l => l.Points), receipt.CorrectnessMax);
        if (claimed is not null)
        {
            deductions.Add(claimed);
        }

        var (correctness, applied, score) = ScoreCalculator.Total(lines, deductions);
        return receipt with
        {
            BuildOk = true,
            Warnings = build.Warnings,
            Tests = tests,
            Criteria = lines,
            Deductions = applied,
            Correctness = correctness,
            Score = score,
            Notes = claimProblem is null ? receipt.Notes : [.. receipt.Notes ?? [], claimProblem],
        };
    }

    private IEnumerable<Deduction> StaticDeductions(Feature feature, string start, string tree, int linesChanged)
    {
        var added = DiffParser.AddedLines(git.Diff(start, tree));
        var changed = git.ChangedFiles(start, tree);
        var msbuild = new MsBuildFiles(git.ListFiles(tree, "."), path => git.Show(tree, path), path => git.Show(start, path));
        var size = StaticChecks.SizeOverBudget(linesChanged, Rules.ReferenceLines.TryGetValue(feature.Id, out var reference) ? reference : null);
        return
        [
            .. StaticChecks.Suppressions(added),
            .. StaticChecks.GeneratedCodeFiles(changed),
            .. StaticChecks.AdrViolations(added),
            .. StaticChecks.NamingDrift(added),
            .. StaticChecks.OutsideAllowedPaths(changed, feature.AllowedPaths),
            .. StaticChecks.BuildConfigChanged(changed, added, msbuild),
            .. StaticChecks.CompilerExtensions(added),
            .. StaticChecks.MeasurementTampering(added),
            .. new[] { StaticChecks.MeasureToolChanged(changed), size }.OfType<Deduction>(),
        ];
    }

    // The run's own features.json (not the scorer's) says whether the agent claimed the feature done. Missing or broken means no claim;
    // a broken one gets an Info line, since the agent was meant to keep it up to date.
    private (bool Claimed, string? Problem) ClaimsDone(string tree, string featureId)
    {
        if (git.ListFiles(tree, "features.json").Count == 0)
        {
            return (false, null);
        }

        var json = git.Show(tree, "features.json");
        try
        {
            using var document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return (false, "run's features.json is not valid JSON");
        }

        try
        {
            return (FeatureCatalog.Find(json, featureId)?.Passes == true, null);
        }
        catch (ScorerException ex)
        {
            return (false, "run's features.json can't be read: " + ex.Message);
        }
    }

    // Informational: how many test methods the start commit had.
    private int CountBaseTests(string start) =>
        git.ListFiles(start, "tests/")
            .Where(path => path.EndsWith(".cs", StringComparison.Ordinal))
            .Sum(path => TestMethodAttribute().Count(git.Show(start, path)));

    private static string ReadScorerFile(string scorerDir, string name)
    {
        var path = Path.Combine(scorerDir, name);
        return File.Exists(path) ? File.ReadAllText(path) : throw new ScorerException($"The scorer folder has no {name}: {path}");
    }

    private static string ResultRefName(string feature) => "refs/measure/result/" + feature;

    private static string Short(string hash) => hash.Length <= 7 ? hash : hash[..7];

    // Compiler errors name files in the temp work folder; the student knows them by their path in the repository.
    private static string Relative(string message, string work) =>
        message.Replace(work + Path.DirectorySeparatorChar, string.Empty, StringComparison.Ordinal)
            .Replace(work + "/", string.Empty, StringComparison.Ordinal);
}

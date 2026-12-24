using System.Text.RegularExpressions;

namespace Measure.Scorer;

/// <summary>
/// Measures one run: snapshots the student's working folder, builds and tests a copy of it with the scorer's own build files and
/// acceptance tests, applies the static checks to the diff since the start and prints the receipt. Writes nothing to the student's
/// working folder or index; only the log under the home folder and the result ref.
/// </summary>
internal sealed partial class MeasureCommand(GitClient git, DotnetSteps dotnet, RunLog log, TextWriter output, TextWriter error)
{
    // Root build files that decide how the run is compiled and analysed. The scorer's copies replace the run's.
    private static readonly string[] BuildFiles = ["Directory.Build.props", "Directory.Packages.props", "global.json", ".editorconfig"];

    private static readonly string[] SkippedScorerFolders = ["bin", "obj", "TestResults"];

    private const string MeasureTool = "tools/measure";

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
            EarlierMeasurements: log.CountEarlier(feature.Id, start, tree),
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
            Score: 0);
        var (added, removed) = git.NumStat(start, tree, "src", "tests");
        receipt = receipt with { LinesAdded = added, LinesRemoved = removed };

        var temp = TempFolder.Create();
        try
        {
            var work = Path.Combine(temp.Path, "work");
            git.Materialize(tree, work);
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
    /// one. The notes explain what the student cannot see otherwise.
    /// </summary>
    private Receipt WithStatus(Receipt receipt, bool explicitSeed)
    {
        var (feature, start) = (receipt.Feature, receipt.StartCommit);
        var hasResultRef = log.TryReadOfficial(feature, start, out _);
        var loggedOfficial = log.HasOfficialEntry(feature, start);
        var notes = new List<string>();
        if (!hasResultRef && loggedOfficial)
        {
            notes.Add($"the official result ref ({ResultRefName(feature)}) was missing; the log has an official measurement of this run");
        }

        if (log.UnmeasuredPreviousStart(feature, start) is { } previous)
        {
            notes.Add($"start moved over an unmeasured run (previous start {Short(previous)})");
        }

        return receipt with
        {
            Official = !explicitSeed && !hasResultRef && !loggedOfficial,
            ExplicitSeed = explicitSeed,
            Notes = notes,
        };
    }

    private Receipt BuildAndScore(Receipt receipt, Feature feature, string start, string scorerDir, string work, string resultsDir)
    {
        // The run's code and tests execute in the work folder between the steps and could rewrite build files or the acceptance tests,
        // so the scorer's files are put back before every step that builds.
        PrepareWorkFolder(scorerDir, work);
        var build = dotnet.Build(work);
        if (!build.Ok)
        {
            var criteria = feature.AcceptanceCriteria.Select((text, i) => ScoreCalculator.NotMeasured(i + 1, text)).ToList();
            var errors = ScoreCalculator.BuildFails([.. build.Errors.Select(e => Relative(e, work))]);
            return receipt with { Warnings = build.Warnings, Criteria = criteria, Deductions = errors, Correctness = 0, Score = 0 };
        }

        var tests = dotnet.Test(work);
        PrepareWorkFolder(scorerDir, work);
        var regression = dotnet.Regression(work, git, start);
        regression = regression with { CompileErrors = [.. regression.CompileErrors.Select(e => Relative(e, work))] };
        var regressionClean = ScoreCalculator.IsClean(regression);

        var expected = Enumerable.Range(1, feature.AcceptanceCriteria.Count).ToList();
        PrepareWorkFolder(scorerDir, work);
        var results = dotnet.RunAcceptance(work, feature.Id, receipt.Seed, resultsDir, expected);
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
        var claimed = ScoreCalculator.ClaimedDone(ClaimsDone(receipt.RunTree, feature.Id), lines.Sum(l => l.Points), receipt.CorrectnessMax);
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
        };
    }

    private IEnumerable<Deduction> StaticDeductions(Feature feature, string start, string tree, int linesChanged)
    {
        var added = DiffParser.AddedLines(git.Diff(start, tree));
        var changed = git.ChangedFiles(start, tree);
        var size = StaticChecks.SizeOverBudget(linesChanged, Rules.ReferenceLines.TryGetValue(feature.Id, out var reference) ? reference : null);
        return
        [
            .. StaticChecks.Suppressions(added),
            .. StaticChecks.AdrViolations(added),
            .. StaticChecks.NamingDrift(added),
            .. StaticChecks.OutsideAllowedPaths(changed, feature.AllowedPaths),
            .. StaticChecks.BuildConfigChanged(changed, added),
            .. new[] { StaticChecks.MeasureToolChanged(changed), size }.OfType<Deduction>(),
        ];
    }

    // The run's own features.json (not the scorer's) says whether the agent claimed the feature done. Missing or broken means no claim.
    private bool ClaimsDone(string tree, string featureId)
    {
        try
        {
            return FeatureCatalog.Find(git.Show(tree, "features.json"), featureId)?.Passes == true;
        }
        catch (ScorerException)
        {
            return false;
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

    /// <summary>
    /// The run is compiled with the scorer's build files and acceptance tests, never its own: every build configuration file outside
    /// tools/measure is removed (at any depth), the scorer's root copies are put in, and tools/measure is replaced as a whole
    /// (without build output).
    /// </summary>
    private static void PrepareWorkFolder(string scorerDir, string work)
    {
        var measure = Path.Combine(work, MeasureTool);
        foreach (var file in Directory.EnumerateFiles(work, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(work, file).Replace('\\', '/');
            if (!relative.StartsWith(MeasureTool + "/", StringComparison.Ordinal) && StaticChecks.IsBuildConfigFile(relative))
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }
        }

        foreach (var name in BuildFiles)
        {
            var source = Path.Combine(scorerDir, name);
            if (File.Exists(source))
            {
                File.Copy(source, Path.Combine(work, name), overwrite: true);
            }
        }

        if (Directory.Exists(measure))
        {
            Directory.Delete(measure, recursive: true);
        }

        var scorerMeasure = Path.Combine(scorerDir, MeasureTool);
        if (!Directory.Exists(scorerMeasure))
        {
            throw new ScorerException($"The scorer folder has no {MeasureTool}: {scorerMeasure}");
        }

        CopyFolder(scorerMeasure, measure);
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (var folder in Directory.EnumerateDirectories(source))
        {
            if (!SkippedScorerFolders.Contains(Path.GetFileName(folder)))
            {
                CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
            }
        }
    }

    private static string ResultRefName(string feature) => "refs/measure/result/" + feature;

    private static string Short(string hash) => hash.Length <= 7 ? hash : hash[..7];

    // Compiler errors name files in the temp work folder; the student knows them by their path in the repository.
    private static string Relative(string message, string work) =>
        message.Replace(work + Path.DirectorySeparatorChar, string.Empty, StringComparison.Ordinal)
            .Replace(work + "/", string.Empty, StringComparison.Ordinal);
}

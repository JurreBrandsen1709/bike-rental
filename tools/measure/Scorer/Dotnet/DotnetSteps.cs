using System.Globalization;
using System.Text.Json;

namespace Measure.Scorer;

internal sealed record BuildResult(bool Ok, int Warnings, IReadOnlyList<string> Errors);

/// <summary>
/// What the base tests did against the run's code. <paramref name="Completed"/> is false when there is no trustworthy test result:
/// it did not compile, the test run printed no summary, a reported failure has no name, or the exit code is non-zero without any failure
/// (for example after a test host crash). <paramref name="FailedTests"/> then says nothing. <paramref name="Tampering"/> is what the
/// source check after the build and the scan of the assemblies the base tests load found.
/// </summary>
internal sealed record RegressionResult(
    bool Compiles, bool Completed, IReadOnlyList<string> CompileErrors, IReadOnlyList<string> FailedTests, IReadOnlyList<Finding>? Tampering = null);

/// <summary>
/// The acceptance results per criterion, and what the source check and the scan of the assemblies the acceptance tests load found.
/// </summary>
internal sealed record AcceptanceRun(IReadOnlyList<CriterionResult> Results, IReadOnlyList<Finding> Tampering);

/// <summary>Builds and tests a materialised run with the dotnet CLI. Always works in a folder it is given, never in the student's own.</summary>
internal sealed class DotnetSteps(IProcessRunner runner)
{
    private const string Solution = "BikeRental.sln";
    private const string BaseTestsFolder = "tests/";
    private const string AcceptanceProject = "tools/measure/Acceptance";
    private const string AcceptanceProjectFile = AcceptanceProject + "/Acceptance.csproj";

    // Student code can hang (endless loop, deadlock). A hung test host is stopped after two minutes and the run counts as not finished.
    private static readonly string[] HangTimeoutArgs = ["--blame-hang-timeout", "2m"];

    // No MSBuild nodes or compiler servers outlive a step (they would keep the work folder busy and the process pipes open), and no
    // Directory.Build.rsp or MSBuild.rsp adds switches to the scorer's command line.
    private static readonly string[] NoBuildServers = ["-nodeReuse:false", "--disable-build-servers", "-noAutoResponse"];

    // Warnings are counted, so they must not turn into errors. --no-incremental makes every run report all warnings.
    private static readonly string[] BuildArgs = ["build", Solution, "--no-incremental", "-p:TreatWarningsAsErrors=false", "-tl:off", "-nologo", .. NoBuildServers];
    private static readonly string[] RegressionTestArgs =
        ["test", Solution, "--no-build", "-tl:off", "-nologo", "--logger", "console;verbosity=normal", .. HangTimeoutArgs, .. NoBuildServers];

    private static readonly string[] AcceptanceBuildArgs =
        ["build", AcceptanceProject, "-p:TreatWarningsAsErrors=false", "-tl:off", "-nologo", .. NoBuildServers];

    // A test project alone, against the src assemblies the build before it left: no src project is compiled, so no code of the run's
    // (a source generator, an analyzer) runs while the tests compile.
    private static string[] TestProjectBuildArgs(string project) =>
        ["build", project, "--no-dependencies", "-p:TreatWarningsAsErrors=false", "-tl:off", "-nologo", .. NoBuildServers];

    // The run's own tests run last, in a work folder that was reset to the snapshot, so they build first.
    private static readonly string[] OwnTestArgs =
        ["test", Solution, "-p:TreatWarningsAsErrors=false", "-tl:off", "-nologo", "--logger", "console;verbosity=normal", .. HangTimeoutArgs, .. NoBuildServers];

    private static readonly JsonSerializerOptions ResultOptions = new(JsonSerializerDefaults.Web);

    // The parsers read English output; these make dotnet and MSBuild print English on any machine.
    private static readonly Dictionary<string, string> EnglishOutput = new()
    {
        ["DOTNET_CLI_UI_LANGUAGE"] = "en",
        ["VSLANG"] = "1033",
    };

    internal BuildResult Build(string workDir) => Build(workDir, BuildArgs);

    private BuildResult Build(string workDir, string[] args)
    {
        var result = runner.Run("dotnet", args, workDir, EnglishOutput);
        var errors = OutputParsers.CompileErrors(result.StdOut);
        if (result.ExitCode != 0 && errors.Count == 0)
        {
            errors = [$"dotnet build failed (exit code {result.ExitCode}) without a compile error in its output."];
        }

        return new BuildResult(result.ExitCode == 0, OutputParsers.Warnings(result.StdOut) ?? 0, errors);
    }

    /// <summary>Builds the solution and runs the run's own tests (information only).</summary>
    internal TestSummary? Test(string workDir) => RunTests(workDir, OwnTestArgs).Summary;

    /// <summary>
    /// Makes the tests/ folder of <paramref name="workDir"/> exactly the base tests of the start commit: the folder is removed (a link in
    /// its place too, not what it points to) and every base file is written back as committed (also the ones the run deleted or
    /// weakened). The solution file is the start's too, so a test project the run added or a base project it took out of the solution
    /// changes nothing. Then builds, checks that the build left tests/, the solution and the root build files as restored
    /// (<see cref="SourceSnapshot"/>), builds every base test project again on its own from the restored files, checks them again and
    /// scans what every base test project loads (<see cref="AssemblyScan.LoadedProjects"/>), all before any test runs (as Acceptance does).
    /// </summary>
    internal RegressionResult Regression(string workDir, GitClient git, string start)
    {
        var baseFiles = git.ListFiles(start, BaseTestsFolder);
        var startSolution = git.ListFiles(start, Solution).Count > 0 ? git.Show(start, Solution) : null;
        try
        {
            // The whole folder goes, so nothing the run put there (a file, a link to a copy elsewhere) is left for the build to find.
            WorkFolder.RemoveEntry(Path.Combine(workDir, BaseTestsFolder.TrimEnd('/')));
            foreach (var path in baseFiles)
            {
                var target = Path.Combine(workDir, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, git.Show(start, path));
            }

            if (startSolution is not null)
            {
                WorkFolder.RemoveEntry(Path.Combine(workDir, Solution));
                File.WriteAllText(Path.Combine(workDir, Solution), startSolution);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw WorkFolder.Modified(ex);
        }

        string[] sources = [BaseTestsFolder.TrimEnd('/'), Solution, .. WorkFolder.RootFileNames];
        var restored = SourceSnapshot.Take(workDir, sources);
        var build = Build(workDir);
        var changed = restored.Changes(SourceSnapshot.Take(workDir, sources), AssemblyScan.RegressionBuild);
        if (!build.Ok)
        {
            return new RegressionResult(false, false, build.Errors, [], changed);
        }

        // The run's code ran during that build and could have left something the test projects compile that the check above does not
        // see (a file in their obj/ folder). So the restored files go back, without bin/ and obj/, and every base test project is
        // compiled again on its own, with nothing of the run's running. Then checked again and scanned, both before the tests run.
        var projects = baseFiles.Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList();
        try
        {
            restored.RestoreTo(workDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw WorkFolder.Modified(ex);
        }

        foreach (var project in projects)
        {
            var projectBuild = Build(workDir, TestProjectBuildArgs(project));
            if (!projectBuild.Ok)
            {
                return new RegressionResult(false, false, projectBuild.Errors, [], changed);
            }
        }

        // Before the tests run: from then on the run's code executes in the work folder.
        var tampering = projects.SelectMany(project => AssemblyScan.LoadedProjects(workDir, project, AssemblyScan.RegressionBuild)).ToList();
        var rechecked = restored.Changes(SourceSnapshot.Take(workDir, sources), AssemblyScan.RegressionBuild);
        var run = RunTests(workDir, RegressionTestArgs);
        return new RegressionResult(
            true,
            run.IsComplete,
            [],
            run.Summary?.FailedTests ?? [],
            [.. changed.Concat(rechecked).Concat(tampering).DistinctBy(f => (f.What, f.Location))]);
    }

    /// <summary>
    /// Builds the Acceptance project that was copied into <paramref name="workDir"/> against the run's src/, checks that the build left it
    /// and the root build files as copied (<see cref="SourceSnapshot"/>), scans what it loads, runs the tests of one feature and reads the result file each criterion wrote to <paramref name="resultsDir"/>. A criterion in
    /// <paramref name="expectedNumbers"/> without a (readable) result file did not run to the end (compile error, crash) and counts as
    /// example failed.
    /// </summary>
    internal AcceptanceRun RunAcceptance(
        string workDir, string feature, int seed, string resultsDir, IReadOnlyCollection<int>? expectedNumbers = null)
    {
        Directory.CreateDirectory(resultsDir);
        var pattern = $"{feature}-AC*.json";
        foreach (var stale in Directory.EnumerateFiles(resultsDir, pattern))
        {
            File.Delete(stale);
        }

        // Built and checked before the tests run: from then on the run's code executes in the work folder.
        string[] sources = [AcceptanceProject, .. WorkFolder.RootFileNames];
        var restored = SourceSnapshot.Take(workDir, sources);
        var built = runner.Run("dotnet", AcceptanceBuildArgs, workDir, EnglishOutput).ExitCode == 0;
        IReadOnlyList<Finding> tampering = restored.Changes(SourceSnapshot.Take(workDir, sources), AssemblyScan.AcceptanceBuild);
        if (built)
        {
            // As in the regression step: the scorer's files go back without bin/ and obj/, and Acceptance is compiled again on its own.
            try
            {
                restored.RestoreTo(workDir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw WorkFolder.Modified(ex);
            }

            built = runner.Run("dotnet", TestProjectBuildArgs(AcceptanceProject), workDir, EnglishOutput).ExitCode == 0;
            tampering = [.. tampering.Concat(restored.Changes(SourceSnapshot.Take(workDir, sources), AssemblyScan.AcceptanceBuild)).DistinctBy(f => (f.What, f.Location))];
        }

        if (built)
        {
            tampering = [.. tampering, .. AssemblyScan.LoadedProjects(workDir, AcceptanceProjectFile, AssemblyScan.AcceptanceBuild)];
            string[] args = ["test", AcceptanceProject, "--no-build", "--filter", $"TestCategory={feature}", "-tl:off", "-nologo", .. HangTimeoutArgs, .. NoBuildServers];
            var env = new Dictionary<string, string>(EnglishOutput)
            {
                ["MEASURE_SEED"] = seed.ToString(CultureInfo.InvariantCulture),
                ["MEASURE_RESULTS_DIR"] = resultsDir,
            };
            runner.Run("dotnet", args, workDir, env);
        }

        var results = new Dictionary<int, CriterionResult>();
        foreach (var file in Directory.EnumerateFiles(resultsDir, pattern))
        {
            var result = ReadResult(file);
            if (result is not null && result.Feature == feature)
            {
                results[result.Number] = result;
            }
        }

        foreach (var number in expectedNumbers ?? [])
        {
            results.TryAdd(number, new CriterionResult(feature, number, false, 0, 0, ["no result: the acceptance tests did not compile or crashed"]));
        }

        return new AcceptanceRun([.. results.Values.OrderBy(result => result.Number)], tampering);
    }

    private static CriterionResult? ReadResult(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<CriterionResult>(File.ReadAllText(file), ResultOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }


    private TestRun RunTests(string workDir, string[] args)
    {
        var result = runner.Run("dotnet", args, workDir, EnglishOutput);
        return new TestRun(result.ExitCode, OutputParsers.TestSummary(result.StdOut));
    }

    private sealed record TestRun(int ExitCode, TestSummary? Summary)
    {
        // A summary alone is not proof the run finished: every failure must be named, and a non-zero exit needs a failure to explain it.
        public bool IsComplete =>
            Summary is not null
            && Summary.FailedTests.Count == Summary.Failed
            && !(ExitCode != 0 && Summary.Failed == 0);
    }
}

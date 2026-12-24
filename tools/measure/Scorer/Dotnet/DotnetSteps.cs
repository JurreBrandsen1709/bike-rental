namespace Measure.Scorer;

internal sealed record BuildResult(bool Ok, int Warnings, IReadOnlyList<string> Errors);

/// <summary>
/// What the base tests did against the run's code. <paramref name="Completed"/> is false when there is no trustworthy test result:
/// it did not compile, the test run printed no summary, a reported failure has no name, or the exit code is non-zero without any failure
/// (for example after a test host crash). <paramref name="FailedTests"/> then says nothing.
/// </summary>
internal sealed record RegressionResult(bool Compiles, bool Completed, IReadOnlyList<string> CompileErrors, IReadOnlyList<string> FailedTests);

/// <summary>Builds and tests a materialised run with the dotnet CLI. Always works in a folder it is given, never in the student's own.</summary>
internal sealed class DotnetSteps(IProcessRunner runner)
{
    private const string Solution = "BikeRental.sln";
    private const string BaseTestsFolder = "tests/";

    // Warnings are counted, so they must not turn into errors. --no-incremental makes every run report all warnings.
    private static readonly string[] BuildArgs = ["build", Solution, "--no-incremental", "-p:TreatWarningsAsErrors=false", "-tl:off", "-nologo"];
    private static readonly string[] TestArgs = ["test", Solution, "--no-build", "-tl:off", "-nologo", "--logger", "console;verbosity=normal"];

    // The parsers read English output; these make dotnet and MSBuild print English on any machine.
    private static readonly Dictionary<string, string> EnglishOutput = new()
    {
        ["DOTNET_CLI_UI_LANGUAGE"] = "en",
        ["VSLANG"] = "1033",
    };

    internal BuildResult Build(string workDir)
    {
        var result = runner.Run("dotnet", BuildArgs, workDir, EnglishOutput);
        var errors = OutputParsers.CompileErrors(result.StdOut);
        if (result.ExitCode != 0 && errors.Count == 0)
        {
            errors = [$"dotnet build failed (exit code {result.ExitCode}) without a compile error in its output."];
        }

        return new BuildResult(result.ExitCode == 0, OutputParsers.Warnings(result.StdOut) ?? 0, errors);
    }

    internal TestSummary? Test(string workDir) => RunTests(workDir).Summary;

    /// <summary>
    /// Makes the tests/ folder of <paramref name="workDir"/> exactly the base tests of the start commit: files the run added, renamed
    /// or moved are removed, and every base file is written back as committed (also the ones the run deleted or weakened).
    /// Then builds and tests.
    /// </summary>
    internal RegressionResult Regression(string workDir, GitClient git, string start)
    {
        var baseFiles = git.ListFiles(start, BaseTestsFolder);
        RemoveFilesNotIn(Path.Combine(workDir, BaseTestsFolder), workDir, baseFiles);
        foreach (var path in baseFiles)
        {
            var target = Path.Combine(workDir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, git.Show(start, path));
        }

        var build = Build(workDir);
        if (!build.Ok)
        {
            return new RegressionResult(false, false, build.Errors, []);
        }

        var run = RunTests(workDir);
        return new RegressionResult(true, run.IsComplete, [], run.Summary?.FailedTests ?? []);
    }

    private static void RemoveFilesNotIn(string folder, string workDir, IReadOnlyList<string> keep)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        var keepSet = keep.ToHashSet(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(workDir, file).Replace('\\', '/');
            if (!keepSet.Contains(relative))
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }
        }
    }

    private TestRun RunTests(string workDir)
    {
        var result = runner.Run("dotnet", TestArgs, workDir, EnglishOutput);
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

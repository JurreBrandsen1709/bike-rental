namespace Measure.Scorer;

internal sealed record BuildResult(bool Ok, int Warnings, IReadOnlyList<string> Errors);

/// <summary>
/// What the base tests did against the run's code. <paramref name="Completed"/> is false when the tests did not run to a summary
/// (it did not compile, or the test run printed none, for example after a test host crash); <paramref name="FailedTests"/> is then empty and says nothing.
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

    internal BuildResult Build(string workDir)
    {
        var result = runner.Run("dotnet", BuildArgs, workDir);
        var errors = OutputParsers.CompileErrors(result.StdOut);
        if (result.ExitCode != 0 && errors.Count == 0)
        {
            errors = [$"dotnet build failed (exit code {result.ExitCode}) without a compile error in its output."];
        }

        return new BuildResult(result.ExitCode == 0, OutputParsers.Warnings(result.StdOut) ?? 0, errors);
    }

    internal TestSummary? Test(string workDir) =>
        OutputParsers.TestSummary(runner.Run("dotnet", TestArgs, workDir).StdOut);

    /// <summary>
    /// Puts every test file of the start commit back into <paramref name="workDir"/>, replacing what the run did to it
    /// (deleted, renamed, weakened), then builds and tests. Test files the run added stay.
    /// </summary>
    internal RegressionResult Regression(string workDir, GitClient git, string start)
    {
        foreach (var path in git.ListFiles(start, BaseTestsFolder))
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

        var summary = Test(workDir);
        return new RegressionResult(true, summary is not null, [], summary?.FailedTests ?? []);
    }
}

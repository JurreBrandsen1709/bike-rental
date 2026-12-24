namespace Measure.Scorer.Tests;

[TestClass]
public sealed class ProcessRunnerTests
{
    [TestMethod]
    public void Run_CommandWritesStdoutAndStderr_KeepsThemApartAndCombined()
    {
        using var repo = new TempRepo();

        // In a repo without commits this prints "HEAD" on stdout and a "fatal: ..." message on stderr.
        var result = new ProcessRunner().Run("git", ["rev-parse", "HEAD"], repo.Path);

        Assert.AreNotEqual(0, result.ExitCode);
        Assert.AreEqual("HEAD", result.StdOut.Trim());
        StringAssert.Contains(result.Output, "fatal");
        StringAssert.Contains(result.Output, "HEAD");
        Assert.IsFalse(result.StdOut.Contains("fatal", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Run_EnvironmentOverride_IsPassedToProcess()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        var env = new Dictionary<string, string> { ["GIT_DIR"] = Path.Combine(repo.Path, ".git") };

        var result = new ProcessRunner().Run("git", ["rev-parse", "--git-dir"], repo.Path, env);

        Assert.AreEqual(Path.Combine(repo.Path, ".git"), result.StdOut.Trim());
    }
}

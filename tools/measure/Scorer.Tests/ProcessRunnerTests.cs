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

    [TestMethod]
    public void Run_ProcessExceedsTimeout_KillsItAndReportsTimedOut()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("The sleeping command used here is Unix-only.");
        }

        var started = DateTime.UtcNow;

        var result = new ProcessRunner().Run("sh", ["-c", "sleep 30"], Path.GetTempPath(), timeout: TimeSpan.FromMilliseconds(500));

        Assert.AreEqual(-1, result.ExitCode);
        StringAssert.Contains(result.Output, "timed out after");
        Assert.IsTrue(DateTime.UtcNow - started < TimeSpan.FromSeconds(20), "The process was not killed at the timeout.");
    }

    [TestMethod]
    public void Run_ProcessFinishesWithinTimeout_ReturnsItsOwnResult()
    {
        using var repo = new TempRepo();

        var result = new ProcessRunner().Run("git", ["status"], repo.Path, timeout: TimeSpan.FromMinutes(1));

        Assert.AreEqual(0, result.ExitCode);
        Assert.IsFalse(result.Output.Contains("timed out", StringComparison.Ordinal));
    }
}

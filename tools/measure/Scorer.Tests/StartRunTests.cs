namespace Measure.Scorer.Tests;

[TestClass]
public sealed class StartRunTests
{
    [TestMethod]
    public void Run_NoPreviousStart_RecordsAndPrints()
    {
        using var f = new Fixture();

        f.Start(new StartCommand("F2", f.Repo.Path, null));

        Assert.AreEqual(f.First, f.Git.ReadStart("F2"));
        StringAssert.StartsWith(f.Output.ToString(), "Start for F2 recorded at " + f.First[..7]);
    }

    [TestMethod]
    public void Run_PreviousStartNeverMeasured_RefusesWithHint()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));

        var ex = Assert.ThrowsExactly<ScorerException>(() => f.Start(new StartCommand("F2", f.Repo.Path, f.Second)));

        StringAssert.Contains(ex.Message, "--force");
        Assert.AreEqual(f.First, f.Git.ReadStart("F2"), "the old start stays");
    }

    [TestMethod]
    public void Run_PreviousStartNeverMeasuredWithForce_ReplacesAndMarksIt()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));

        f.Start(new StartCommand("F2", f.Repo.Path, f.Second, Force: true));

        Assert.AreEqual(f.Second, f.Git.ReadStart("F2"));
        Assert.AreEqual(f.First, f.Log.UnmeasuredPreviousStart("F2", f.Second));
    }

    [TestMethod]
    public void Run_PreviousStartMeasured_ReplacesWithoutForce()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));
        f.Log.SaveOfficial(SampleReceipts.Partial() with { StartCommit = f.First });

        f.Start(new StartCommand("F2", f.Repo.Path, f.Second));

        Assert.AreEqual(f.Second, f.Git.ReadStart("F2"));
        Assert.IsNull(f.Log.UnmeasuredPreviousStart("F2", f.Second));
    }

    [TestMethod]
    public void Run_SameCommitAgain_IsAllowed()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));

        f.Start(new StartCommand("F2", f.Repo.Path, null));

        Assert.AreEqual(f.First, f.Git.ReadStart("F2"));
        Assert.IsNull(f.Log.UnmeasuredPreviousStart("F2", f.First));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _home = Path.Combine(Path.GetTempPath(), "measure home " + Guid.NewGuid().ToString("N"));

        public Fixture()
        {
            Repo.Write("a.txt", "a");
            Second = Repo.Commit("first");
            Repo.Write("a.txt", "b");
            First = Repo.Commit("second");
            Git = new GitClient(Repo.Path, new ProcessRunner());
            Log = new RunLog(_home, Git);
        }

        public TempRepo Repo { get; } = new();

        /// <summary>HEAD, where a start without --at goes.</summary>
        public string First { get; }

        /// <summary>The commit before HEAD.</summary>
        public string Second { get; }

        public GitClient Git { get; }

        public RunLog Log { get; }

        public StringWriter Output { get; } = new();

        public void Start(StartCommand command) => new StartRun(Git, Log, Output).Run(command);

        public void Dispose()
        {
            Repo.Dispose();
            if (Directory.Exists(_home))
            {
                Directory.Delete(_home, recursive: true);
            }
        }
    }
}

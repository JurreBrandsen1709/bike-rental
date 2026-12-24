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
        Assert.AreEqual(f.First, f.Log.UnmeasuredPreviousRun("F2")?.Start);
    }

    [TestMethod]
    public void Run_PreviousStartMeasured_ReplacesWithoutForce()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));
        f.Log.SaveOfficial(SampleReceipts.Partial() with { StartCommit = f.First });

        f.Start(new StartCommand("F2", f.Repo.Path, f.Second));

        Assert.AreEqual(f.Second, f.Git.ReadStart("F2"));
        Assert.IsNull(f.Log.UnmeasuredPreviousRun("F2"));
    }

    [TestMethod]
    public void Run_SameCommitAgainBeforeAnyMeasurement_IsAllowed()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));

        f.Start(new StartCommand("F2", f.Repo.Path, null));

        Assert.AreEqual(f.First, f.Git.ReadStart("F2"));
        Assert.IsNull(f.Log.UnmeasuredPreviousRun("F2"));
        Assert.IsFalse(f.Log.StartForced("F2"));
    }

    [TestMethod]
    public void Run_SameCommitAfterSeedPeeks_RequiresForce()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));
        f.Log.Append(SampleReceipts.Partial() with { StartCommit = f.First, Official = false, ExplicitSeed = true, Seed = 1 });
        f.Log.Append(SampleReceipts.Partial() with { StartCommit = f.First, Official = false, ExplicitSeed = true, Seed = 2 });

        var ex = Assert.ThrowsExactly<ScorerException>(() => f.Start(new StartCommand("F2", f.Repo.Path, null)));

        StringAssert.Contains(ex.Message, "2 measurements but no official one");
        StringAssert.Contains(ex.Message, "--force");
        f.Start(new StartCommand("F2", f.Repo.Path, null, Force: true));
        Assert.AreEqual((f.First, 2), f.Log.UnmeasuredPreviousRun("F2"));
        Assert.IsTrue(f.Log.StartForced("F2"));
    }

    [TestMethod]
    public void Run_OtherCommitAfterSeedPeeksInRepeatRun_RequiresForce()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));
        var official = SampleReceipts.Partial() with { StartCommit = f.First, Official = true };
        f.Log.SaveOfficial(official);
        f.Log.Append(official);
        f.Start(new StartCommand("F2", f.Repo.Path, null, Force: true));
        f.Log.Append(SampleReceipts.Partial() with { StartCommit = f.First, Official = false, ExplicitSeed = true, Seed = 1 });

        var ex = Assert.ThrowsExactly<ScorerException>(() => f.Start(new StartCommand("F2", f.Repo.Path, f.Second)));

        StringAssert.Contains(ex.Message, "1 measurement but no official one");
        f.Start(new StartCommand("F2", f.Repo.Path, f.Second, Force: true));
        Assert.AreEqual((f.First, 1), f.Log.UnmeasuredPreviousRun("F2"));
    }

    [TestMethod]
    public void Run_StartRefDeletedAndLoggedStartUnmeasured_RefusesWithoutForce()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));
        f.Repo.Git("update-ref", "-d", "refs/measure/start/F2");

        var ex = Assert.ThrowsExactly<ScorerException>(() => f.Start(new StartCommand("F2", f.Repo.Path, f.Second)));

        StringAssert.Contains(ex.Message, "never measured");
        f.Start(new StartCommand("F2", f.Repo.Path, f.Second, Force: true));
        Assert.AreEqual(f.First, f.Log.UnmeasuredPreviousRun("F2")?.Start);
    }

    [TestMethod]
    public void Run_SameCommitWithOfficialResult_RequiresForce()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));
        f.Log.Append(SampleReceipts.Partial() with { StartCommit = f.First, Official = true });

        var ex = Assert.ThrowsExactly<ScorerException>(() => f.Start(new StartCommand("F2", f.Repo.Path, null)));

        StringAssert.Contains(ex.Message, "already has an official result");
        StringAssert.Contains(ex.Message, "--force");
        f.Start(new StartCommand("F2", f.Repo.Path, null, Force: true));
        Assert.AreEqual(f.First, f.Git.ReadStart("F2"));
    }

    [TestMethod]
    public void Run_CommitMeasuredInAnEarlierRun_RequiresForce()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));
        f.Log.Append(SampleReceipts.Partial() with { StartCommit = f.First, Official = true });
        f.Start(new StartCommand("F2", f.Repo.Path, f.Second));
        f.Log.Append(SampleReceipts.Partial() with { StartCommit = f.Second, Official = true });

        Assert.ThrowsExactly<ScorerException>(() => f.Start(new StartCommand("F2", f.Repo.Path, f.First)));
    }

    [TestMethod]
    public void Run_RefMovedByHandThenStartThere_RequiresForce()
    {
        using var f = new Fixture();
        f.Start(new StartCommand("F2", f.Repo.Path, null));
        f.Repo.Git("update-ref", "refs/measure/start/F2", f.Second);

        var ex = Assert.ThrowsExactly<ScorerException>(() => f.Start(new StartCommand("F2", f.Repo.Path, f.Second)));

        StringAssert.Contains(ex.Message, $"already has a start ({f.First[..7]}) that was never measured");
        f.Start(new StartCommand("F2", f.Repo.Path, f.Second, Force: true));
        Assert.AreEqual(f.First, f.Log.UnmeasuredPreviousRun("F2")?.Start);
        Assert.IsTrue(f.Log.StartForced("F2"));
    }

    [TestMethod]
    [DataRow("f2")]
    [DataRow("F9")]
    public void Run_FeatureNotInScorerCatalog_RefusesWithoutRecording(string feature)
    {
        using var f = new Fixture();
        using var scorer = new TempRepo();
        var scorerDir = scorer.Path;
        File.WriteAllText(Path.Combine(scorerDir, "features.json"), """{ "features": [ { "id": "F2", "acceptanceCriteria": [], "allowedPaths": [] } ] }""");

        var ex = Assert.ThrowsExactly<ScorerException>(() => f.Start(new StartCommand(feature, f.Repo.Path, null, ScorerDir: scorerDir)));

        Assert.AreEqual($"Unknown feature '{feature}' in the scorer's features.json.", ex.Message);
        Assert.IsNull(f.Git.ReadStart(feature));
        Assert.IsNull(f.Log.LatestStart(feature));
        Assert.AreEqual(string.Empty, f.Output.ToString());
        f.Start(new StartCommand("F2", f.Repo.Path, null, ScorerDir: scorerDir));
        Assert.AreEqual(f.First, f.Git.ReadStart("F2"), "a feature of the catalog starts");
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

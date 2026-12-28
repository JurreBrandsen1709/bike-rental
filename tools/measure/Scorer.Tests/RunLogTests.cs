namespace Measure.Scorer.Tests;

[TestClass]
public sealed class RunLogTests
{
    private static string NewHome() => Path.Combine(Path.GetTempPath(), "measure home " + Guid.NewGuid().ToString("N"));

    [TestMethod]
    public void Receipt_ToJsonThenFromJson_RoundTrips()
    {
        var receipt = SampleReceipts.Partial();

        var copy = Receipt.FromJson(receipt.ToJson());

        Assert.AreEqual(receipt.ToJson(), copy.ToJson());
        Assert.AreEqual(48213, copy.Seed);
        Assert.AreEqual("customer", copy.Deductions[0].Detail.Split('"')[1]);
    }

    [TestMethod]
    public void SaveOfficial_ThenTryReadOfficial_ReturnsSameReceipt()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "a");
        repo.Commit("base");
        var log = new RunLog(NewHome(), new GitClient(repo.Path, new ProcessRunner()));
        var receipt = SampleReceipts.Partial();

        log.SaveOfficial(receipt);
        var found = log.TryReadOfficial("F2", SampleReceipts.Start, out var official);

        Assert.IsTrue(found);
        Assert.IsNotNull(official);
        Assert.AreEqual(receipt.ToJson(), official.ToJson());
        Assert.AreEqual(string.Empty, repo.Git("status", "--porcelain"), "saving the result must not touch the working folder or index");
    }

    [TestMethod]
    public void TryReadOfficial_NothingSaved_ReturnsFalse()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "a");
        repo.Commit("base");
        var log = new RunLog(NewHome(), new GitClient(repo.Path, new ProcessRunner()));

        Assert.IsFalse(log.TryReadOfficial("F2", SampleReceipts.Start, out var official));
        Assert.IsNull(official);
    }

    [TestMethod]
    public void TryReadOfficial_ResultOfOtherStart_ReturnsFalse()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "a");
        repo.Commit("base");
        var log = new RunLog(NewHome(), new GitClient(repo.Path, new ProcessRunner()));
        log.SaveOfficial(SampleReceipts.Partial());

        Assert.IsFalse(log.TryReadOfficial("F2", "0000000000000000000000000000000000000000", out _));
    }

    [TestMethod]
    public void Append_WritesLogLineAndReceiptFile()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));

            var path = log.Append(SampleReceipts.Partial());

            var folder = Path.Combine(home, ".bike-rental-measure");
            Assert.HasCount(1, File.ReadAllLines(Path.Combine(folder, "log.jsonl")));
            Assert.AreEqual(Path.Combine(folder, "receipts"), Path.GetDirectoryName(path));
            StringAssert.StartsWith(Path.GetFileName(path), "F2-a1b2c3d-");
            Assert.AreEqual(SampleReceipts.Partial().ToJson(), Receipt.FromJson(File.ReadAllText(path)).ToJson());
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void Append_TwiceInOneSecond_KeepsBothReceipts()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));

            var first = log.Append(SampleReceipts.Partial());
            var second = log.Append(SampleReceipts.Partial());

            Assert.AreNotEqual(first, second);
            Assert.IsTrue(File.Exists(first));
            Assert.IsTrue(File.Exists(second));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void CountEarlier_SameRunOtherTrees_CountsThoseMeasurements()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            var receipt = SampleReceipts.Partial();
            log.Append(receipt with { RunTree = "1111111111111111111111111111111111111111" });
            log.Append(receipt with { RunTree = "2222222222222222222222222222222222222222" });
            log.Append(receipt with { RunTree = "2222222222222222222222222222222222222222" });
            log.Append(receipt);
            log.Append(receipt with { RunTree = "3333333333333333333333333333333333333333", StartCommit = "other" });
            log.Append(receipt with { RunTree = "4444444444444444444444444444444444444444", Feature = "F1" });

            Assert.AreEqual(4, log.CountEarlier("F2", SampleReceipts.Tree), "measurements of the feature with other code, whatever start they name");
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void CountEarlier_NoLog_ReturnsZero()
    {
        var log = new RunLog(NewHome(), new GitClient(Path.GetTempPath(), new ProcessRunner()));

        Assert.AreEqual(0, log.CountEarlier("F2", SampleReceipts.Tree));
    }

    [TestMethod]
    public void HasOfficialEntry_OfficialMeasurementWithoutRef_ReturnsTrue()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            log.Append(SampleReceipts.Partial(official: true));

            Assert.IsTrue(log.HasOfficialEntry("F2"));
            Assert.IsFalse(log.HasOfficialEntry("F1"));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    [DataRow("score")]
    [DataRow("max")]
    public void CurrentOfficial_LoggedOfficialWithoutScoreOrMax_HasNoScore(string field)
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            log.AppendStart("F2", SampleReceipts.Start, null, forced: false, replacedUnmeasured: false);
            log.Append(SampleReceipts.Partial(official: true));
            var file = Path.Combine(log.Folder, "log.jsonl");
            File.WriteAllText(file, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(file), $"\"{field}\":\\d+,", string.Empty));

            var official = log.CurrentOfficial("F2");

            Assert.IsNotNull(official);
            Assert.IsNull(official.Score);
            Assert.IsNull(official.Max);
            Assert.AreEqual(SampleReceipts.Tree, official.RunTree);
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void CurrentOfficial_LoggedOfficial_HasScoreAndMax()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            log.AppendStart("F2", SampleReceipts.Start, null, forced: false, replacedUnmeasured: false);
            log.Append(SampleReceipts.Partial(official: true) with { Score = 12, CorrectnessMax = 21 });

            var official = log.CurrentOfficial("F2");

            Assert.AreEqual(12, official!.Score);
            Assert.AreEqual(21, official.Max);
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void HasOfficialEntry_OfficialBeforeNewStartOfSameCommit_ReturnsFalse()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            log.AppendStart("F2", SampleReceipts.Start, null, forced: false, replacedUnmeasured: false);
            log.Append(SampleReceipts.Partial(official: true));
            log.AppendStart("F2", SampleReceipts.Start, SampleReceipts.Start, forced: false, replacedUnmeasured: false);

            Assert.IsFalse(log.HasOfficialEntry("F2"), "a new start begins a new run, also from the same commit");
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void MeasurementsInCurrentRun_MeasurementsBeforeLatestStartAndOtherFeatures_NotCounted()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            log.AppendStart("F2", SampleReceipts.Start, null, forced: false, replacedUnmeasured: false);
            log.Append(SampleReceipts.Partial());
            log.AppendStart("F2", SampleReceipts.Start, SampleReceipts.Start, forced: false, replacedUnmeasured: false);
            Assert.AreEqual(0, log.MeasurementsInCurrentRun("F2"));

            log.Append(SampleReceipts.Partial() with { ExplicitSeed = true, Seed = 1 });
            log.Append(SampleReceipts.Partial() with { ExplicitSeed = true, Seed = 2 });
            log.Append(SampleReceipts.Partial() with { Feature = "F1" });

            Assert.AreEqual(2, log.MeasurementsInCurrentRun("F2"));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void CountEarlier_MeasurementsBeforeLatestStart_NotCounted()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            log.Append(SampleReceipts.Partial() with { RunTree = "1111111111111111111111111111111111111111" });
            log.AppendStart("F2", SampleReceipts.Start, SampleReceipts.Start, forced: false, replacedUnmeasured: false);
            log.Append(SampleReceipts.Partial() with { RunTree = "2222222222222222222222222222222222222222" });

            Assert.AreEqual(1, log.CountEarlier("F2", SampleReceipts.Tree));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void UnmeasuredPreviousRun_LatestStartReplacedUnmeasured_ReturnsPreviousAndCount()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            log.AppendStart("F2", "old", null, forced: false, replacedUnmeasured: false);
            log.AppendStart("F2", SampleReceipts.Start, "old", forced: true, replacedUnmeasured: true, replacedMeasurements: 3);

            Assert.AreEqual(("old", 3), log.UnmeasuredPreviousRun("F2"));
            Assert.IsTrue(log.StartForced("F2"));
            Assert.IsNull(log.UnmeasuredPreviousRun("F1"));
            Assert.IsFalse(log.StartForced("F1"));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void HasOfficial_ResultRefOnly_ReturnsTrue()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "a");
        repo.Commit("base");
        var log = new RunLog(NewHome(), new GitClient(repo.Path, new ProcessRunner()));
        log.SaveOfficial(SampleReceipts.Partial());

        Assert.IsTrue(log.HasOfficial("F2", SampleReceipts.Start));
    }

    [TestMethod]
    public void LatestStart_SeveralStartEvents_ReturnsLastOfThatFeature()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            Assert.IsNull(log.LatestStart("F2"));
            log.AppendStart("F2", "a", null, forced: false, replacedUnmeasured: false);
            log.AppendStart("F2", "b", "a", forced: false, replacedUnmeasured: false);
            log.AppendStart("F1", "c", null, forced: false, replacedUnmeasured: false);

            Assert.AreEqual("b", log.LatestStart("F2"));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void EarlierOfficialRuns_OfficialInEarlierRunsOfAnyStart_ReturnsThoseInOrder()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            var start = SampleReceipts.Start;
            log.AppendStart("F2", start, null, forced: false, replacedUnmeasured: false);
            log.Append(SampleReceipts.Partial() with { Official = true, Score = 12, CorrectnessMax = 21 });
            log.Append(SampleReceipts.Partial() with { Official = false, Score = 15 });
            log.AppendStart("F2", "other", start, forced: true, replacedUnmeasured: false);
            log.Append(SampleReceipts.Partial() with { StartCommit = "other", Official = true, Score = 18, CorrectnessMax = 21 });
            log.Append(SampleReceipts.Partial() with { Feature = "F1", Official = true, Score = 1 });
            log.AppendStart("F2", start, start, forced: true, replacedUnmeasured: false);
            log.Append(SampleReceipts.Partial() with { Official = true, Score = 20, CorrectnessMax = 21 });

            var previous = log.EarlierOfficialRuns("F2");

            Assert.HasCount(2, previous);
            Assert.AreEqual((12, 21), previous[0]);
            Assert.AreEqual((18, 21), previous[1]);
            Assert.IsTrue(log.HasAnyOfficial("F2", start));
            Assert.IsTrue(log.HasAnyOfficial("F2", "other"));
            Assert.IsFalse(log.HasAnyOfficial("F2", "never started"));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void HasOfficialEntry_PeekUnderAnotherStartAfterLatestStartEvent_Counts()
    {
        var home = NewHome();
        try
        {
            var log = new RunLog(home, new GitClient(home, new ProcessRunner()));
            log.AppendStart("F2", SampleReceipts.Start, null, forced: false, replacedUnmeasured: false);
            log.Append(SampleReceipts.Partial(official: true) with { StartCommit = "moved by hand" });

            Assert.IsTrue(log.HasOfficialEntry("F2"), "the run is the log's, not the start ref's");
            Assert.AreEqual(1, log.CountEarlier("F2", SampleReceipts.Tree + "x"));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [TestMethod]
    public void InDefaultHome_TempHome_IsFalseAndFolderIsUnderIt()
    {
        var home = NewHome();
        var log = new RunLog(home, new GitClient(home, new ProcessRunner()));

        Assert.IsFalse(log.InDefaultHome);
        Assert.AreEqual(Path.Combine(home, ".bike-rental-measure"), log.Folder);
        var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.IsTrue(new RunLog(userHome, new GitClient(home, new ProcessRunner())).InDefaultHome, "only reads the path, writes nothing");
    }
}


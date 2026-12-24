namespace Measure.Scorer.Tests;

[TestClass]
public sealed class ProgramArgsTests
{
    [TestMethod]
    public void ParseArgs_MeasureWithSeed_ReturnsMeasureCommand()
    {
        var command = Program.ParseArgs(
            ["measure", "F2", "--repo", "/r", "--scorer-dir", "/s", "--scorer-commit", "abc1234", "--seed", "48213"]);

        Assert.AreEqual(new MeasureCommandArgs("F2", "/r", "/s", "abc1234", 48213), command);
    }

    [TestMethod]
    public void ParseArgs_MeasureWithScorerRef_SetsScorerRef()
    {
        var command = Program.ParseArgs(
            ["measure", "F2", "--repo", "/r", "--scorer-dir", "/s", "--scorer-commit", "abc1234", "--scorer-ref", "feature/run-scoring"]);

        Assert.AreEqual("feature/run-scoring", Assert.IsInstanceOfType<MeasureCommandArgs>(command).ScorerRef);
    }

    [TestMethod]
    public void ParseArgs_StartWithAt_ReturnsStartCommandWithAt()
    {
        var command = Program.ParseArgs(["start", "F2", "--repo", "/r", "--at", "start/F2", "--scorer-dir", "/s"]);

        Assert.AreEqual(new StartCommand("F2", "/r", "start/F2", ScorerDir: "/s"), command);
    }

    [TestMethod]
    public void ParseArgs_CompareTwoFiles_PutsOneOnEachSide()
    {
        var command = Program.ParseArgs(["compare", "x.json", "y.json"]);

        var compare = Assert.IsInstanceOfType<CompareCommand>(command);
        string[] expectedX = ["x.json"];
        string[] expectedY = ["y.json"];
        CollectionAssert.AreEqual(expectedX, compare.X.ToArray());
        CollectionAssert.AreEqual(expectedY, compare.Y.ToArray());
    }

    [TestMethod]
    public void ParseArgs_CompareWithSides_ReadsBothLists()
    {
        var command = Program.ParseArgs(["compare", "--x", "a", "b", "--y", "c"]);

        var compare = Assert.IsInstanceOfType<CompareCommand>(command);
        string[] expectedX = ["a", "b"];
        string[] expectedY = ["c"];
        CollectionAssert.AreEqual(expectedX, compare.X.ToArray());
        CollectionAssert.AreEqual(expectedY, compare.Y.ToArray());
    }

    [TestMethod]
    public void ParseArgs_MissingRepo_ThrowsUsageException()
    {
        Assert.ThrowsExactly<UsageException>(() => Program.ParseArgs(["start", "F2"]));
    }

    [TestMethod]
    public void ParseArgs_StartWithoutScorerDir_ThrowsUsageException()
    {
        Assert.ThrowsExactly<UsageException>(() => Program.ParseArgs(["start", "F2", "--repo", "/r"]));
    }

    [TestMethod]
    public void ParseArgs_NegativeSeedUnderCultureWithOtherMinusSign_ParsesInvariant()
    {
        var culture = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "~";
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = culture;
        try
        {
            var command = Program.ParseArgs(["measure", "F2", "--repo", "/r", "--scorer-dir", "/s", "--scorer-commit", "abc", "--seed", "-5"]);

            Assert.AreEqual(-5, Assert.IsInstanceOfType<MeasureCommandArgs>(command).Seed);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public void ParseArgs_SeedNotANumber_ThrowsUsageException()
    {
        Assert.ThrowsExactly<UsageException>(() =>
            Program.ParseArgs(["measure", "F2", "--repo", "/r", "--scorer-dir", "/s", "--scorer-commit", "abc", "--seed", "12a"]));
    }

    [TestMethod]
    public void ParseArgs_StartWithForce_SetsForce()
    {
        var command = Program.ParseArgs(["start", "F2", "--force", "--repo", "/r", "--at", "main", "--scorer-dir", "/s"]);

        Assert.AreEqual(new StartCommand("F2", "/r", "main", Force: true, ScorerDir: "/s"), command);
    }

    [TestMethod]
    public void ParseArgs_StartWithoutForce_ForceIsFalse()
    {
        var command = Assert.IsInstanceOfType<StartCommand>(Program.ParseArgs(["start", "F2", "--repo", "/r", "--scorer-dir", "/s"]));

        Assert.IsFalse(command.Force);
    }
}


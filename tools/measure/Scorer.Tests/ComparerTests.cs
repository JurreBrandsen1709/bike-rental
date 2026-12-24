namespace Measure.Scorer.Tests;

[TestClass]
public sealed class ComparerTests
{
    private const string Ac4Text = "Given a rental returned 48 hours and 1 minute after its start, then LateFee is 20.00";

    private static CriterionLine Ac4(int points) =>
        new(4, Ac4Text, points, Rules.PointsPerCriterion, points > 0, points == Rules.PointsPerCriterion ? 0 : 6, Rules.GeneratedCases + 1, []);

    private static Receipt Make(int ac4Points, params Deduction[] deductions) => Make(ac4Points, official: true, deductions);

    private static Receipt Make(int ac4Points, bool official, params Deduction[] deductions)
    {
        CriterionLine[] criteria = [SampleReceipts.Full(1), Ac4(ac4Points)];
        var (correctness, applied, score) = ScoreCalculator.Total(criteria, deductions);
        return SampleReceipts.Partial(official) with
        {
            Criteria = criteria,
            Deductions = applied,
            Correctness = correctness,
            Score = score,
        };
    }

    private static Deduction Drift(string location) => new("NamingDrift", 1, "naming drift: \"customer\"", location);

    private static string[] LinesOf(string text) => text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0).ToArray();

    [TestMethod]
    public void Compare_OneCriterionDropped_ShowsOnlyThatLineWithMinusTwo()
    {
        var lines = LinesOf(Comparer.Compare([Make(Rules.PointsPerCriterion)], [Make(Rules.PartialPoints)]));

        Assert.HasCount(2, lines);
        StringAssert.StartsWith(lines[0], "AC4 Given a rental returned 48 hours and 1 minute");
        StringAssert.Contains(lines[0], "…");
        StringAssert.EndsWith(lines[0], "3 → 1 (−2)");
        Assert.AreEqual("Score: 6/6 → 4/6 (−2)", lines[1]);
    }

    [TestMethod]
    public void Compare_NewDeduction_ShowsDeductionWithLocation()
    {
        var lines = LinesOf(Comparer.Compare(
            [Make(Rules.PointsPerCriterion)], [Make(Rules.PointsPerCriterion, Drift("src/BikeRental.Domain/Rental.cs:41"))]));

        Assert.HasCount(2, lines);
        StringAssert.StartsWith(lines[0], "naming drift: \"customer\" in src/BikeRental.Domain/Rental.cs:41");
        StringAssert.EndsWith(lines[0], "0 → −1 (−1)");
        Assert.AreEqual("Score: 6/6 → 5/6 (−1)", lines[1]);
    }

    [TestMethod]
    public void Compare_SeveralReceiptsPerSide_ShowsHowOftenEachLineWasLost()
    {
        var full = Make(Rules.PointsPerCriterion);
        var partial = Make(Rules.PartialPoints);

        var lines = LinesOf(Comparer.Compare([full, full, partial], [partial, partial, partial]));

        Assert.HasCount(2, lines);
        StringAssert.StartsWith(lines[0], "AC4 Given a rental returned");
        StringAssert.EndsWith(lines[0], "lost in 1/3 → 3/3 (avg −1.33)");
        Assert.AreEqual("Average score: 5.33/6 → 4/6 (−1.33)", lines[1]);
    }

    [TestMethod]
    public void Compare_SeveralReceiptsPerSideWithDifferentCounts_OmitsLinesThatBehaveTheSame()
    {
        var full = Make(Rules.PointsPerCriterion);
        var partial = Make(Rules.PartialPoints);

        var lines = LinesOf(Comparer.Compare([full, full, full], [partial, partial]));

        Assert.HasCount(2, lines);
        StringAssert.StartsWith(lines[0], "AC4 ");
        StringAssert.EndsWith(lines[0], "lost in 0/3 → 2/2 (avg −2)");
        Assert.AreEqual("Average score: 6/6 → 4/6 (−2)", lines[1]);
    }

    [TestMethod]
    public void Compare_DifferentFeatures_Throws()
    {
        var other = Make(Rules.PointsPerCriterion) with { Feature = "F3" };

        var ex = Assert.Throws<ScorerException>(() => Comparer.Compare([Make(Rules.PointsPerCriterion)], [other]));

        Assert.AreEqual("Can't compare F2 with F3.", ex.Message);
    }

    [TestMethod]
    public void Compare_SameDeductionKeyTwiceInOneReceipt_ComparesCounts()
    {
        var two = Make(Rules.PointsPerCriterion, Drift("src/Rental.cs:41"), Drift("src/Rental.cs:41"));
        var one = Make(Rules.PointsPerCriterion, Drift("src/Rental.cs:41"));

        var lines = LinesOf(Comparer.Compare([two], [one]));

        Assert.HasCount(2, lines);
        StringAssert.EndsWith(lines[0], "−2 → −1 (+1)");
        Assert.AreEqual("Score: 4/6 → 5/6 (+1)", lines[1]);
    }

    [TestMethod]
    public void Compare_DeductionWithoutLocation_IsKeyedOnRuleAndDetail()
    {
        var withBuildError = Make(Rules.PointsPerCriterion, new Deduction("BuildFails", 0, "error CS1002", null));
        var withOther = Make(Rules.PointsPerCriterion, new Deduction("BuildFails", 0, "error CS1003", null));

        var lines = LinesOf(Comparer.Compare([withBuildError], [withOther]));

        Assert.HasCount(2, lines.Where(line => line.Contains("error CS100", StringComparison.Ordinal)).ToArray());
        StringAssert.Contains(lines[0], "error CS1002");
        StringAssert.EndsWith(lines[0], "1× → 0×");
        StringAssert.Contains(lines[1], "error CS1003");
        StringAssert.EndsWith(lines[1], "0× → 1×");
    }

    private static Deduction Warnings(int count) => ScoreCalculator.Warnings(count)!;

    private static Deduction Size(int lines) => new("SizeOverBudget", 2, $"{lines} lines, budget 140", null);

    [TestMethod]
    public void Compare_WarningCountChanges_ShowsOneChangedLine()
    {
        var lines = LinesOf(Comparer.Compare([Make(Rules.PointsPerCriterion, Warnings(3))], [Make(Rules.PointsPerCriterion, Warnings(5))]));

        Assert.HasCount(2, lines);
        StringAssert.StartsWith(lines[0], "5 compiler warning(s) in the build");
        StringAssert.EndsWith(lines[0], "−3 → −5 (−2)");
        Assert.AreEqual("Score: 3/6 → 1/6 (−2)", lines[1]);
    }

    [TestMethod]
    public void Compare_SizeChanges_ShowsOneChangedLine()
    {
        var text = Comparer.Compare([Make(Rules.PointsPerCriterion, Size(312))], [Make(Rules.PointsPerCriterion, new Deduction("SizeOverBudget", 3, "410 lines, budget 140", null))]);

        var lines = LinesOf(text);
        Assert.HasCount(2, lines);
        StringAssert.StartsWith(lines[0], "size over budget: 410 lines, budget 140");
        StringAssert.EndsWith(lines[0], "−2 → −3 (−1)");
    }

    [TestMethod]
    public void Compare_SeveralReceiptsPerSide_AggregatesSingleOccurrenceRuleAcrossDetails()
    {
        var clean = Make(Rules.PointsPerCriterion);

        var lines = LinesOf(Comparer.Compare(
            [clean, Make(Rules.PointsPerCriterion, Warnings(1)), Make(Rules.PointsPerCriterion, Warnings(2))],
            [Make(Rules.PointsPerCriterion, Warnings(3)), Make(Rules.PointsPerCriterion, Warnings(4)), Make(Rules.PointsPerCriterion, Warnings(5))]));

        Assert.HasCount(2, lines);
        StringAssert.EndsWith(lines[0], "found in 2/3 → 3/3 (avg −3)");
        Assert.AreEqual("Average score: 5/6 → 2/6 (−3)", lines[1]);
    }

    [TestMethod]
    public void Compare_CapLine_IsComparedLikeAnyOtherLine()
    {
        var many = Enumerable.Range(1, Rules.DriftMax + 2).Select(i => Drift($"src/A.cs:{i}")).ToArray();
        var capped = Make(Rules.PointsPerCriterion, many);
        var clean = Make(Rules.PointsPerCriterion);

        var text = Comparer.Compare([clean], [capped]);

        StringAssert.Contains(text, $"naming drift counts at most −{Rules.DriftMax}");
        StringAssert.EndsWith(text.TrimEnd(), $"Score: 6/6 → {6 - Rules.DriftMax}/6 (−{Rules.DriftMax})");
    }

    [TestMethod]
    public void Compare_NothingDiffers_SaysNoDifferences()
    {
        var text = Comparer.Compare([Make(Rules.PartialPoints)], [Make(Rules.PartialPoints)]);

        Assert.AreEqual("No differences.", text.Trim());
    }

    [TestMethod]
    public void Compare_SideWithRemeasurement_MentionsReceiptsThatDidNotCount()
    {
        var text = Comparer.Compare(
            [Make(Rules.PointsPerCriterion), Make(Rules.PointsPerCriterion, official: false)], [Make(Rules.PartialPoints), Make(Rules.PartialPoints)]);

        StringAssert.Contains(text, "Average score: 6/6 (includes receipts that didn't count) → 4/6");
    }

    [TestMethod]
    public void Compare_NoReceiptsOnOneSide_Throws()
    {
        Assert.Throws<ScorerException>(() => Comparer.Compare([], [Make(Rules.PartialPoints)]));
    }

    [TestMethod]
    public void ReadReceipt_UnreadableFile_ThrowsNamingTheFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "missing receipt " + Guid.NewGuid().ToString("N") + ".json");

        var ex = Assert.Throws<ScorerException>(() => Comparer.ReadReceipt(path));

        StringAssert.Contains(ex.Message, path);
    }

    [TestMethod]
    public void ReadReceipt_NotJson_ThrowsNamingTheFile()
    {
        using var folder = TempFolder.Create();
        var path = Path.Combine(folder.Path, "broken.json");
        File.WriteAllText(path, "not a receipt");

        var ex = Assert.Throws<ScorerException>(() => Comparer.ReadReceipt(path));

        StringAssert.Contains(ex.Message, path);
    }

    [TestMethod]
    public void ReadReceipt_ReceiptJson_ReturnsReceipt()
    {
        using var folder = TempFolder.Create();
        var path = Path.Combine(folder.Path, "ok.json");
        File.WriteAllText(path, Make(Rules.PartialPoints).ToJson());

        Assert.AreEqual(4, Comparer.ReadReceipt(path).Correctness);
    }
}

namespace Measure.Scorer.Tests;

[TestClass]
public sealed class ScoreCalculatorTests
{
    private const int FullCases = Rules.GeneratedCases + 1;

    private static CriterionLine Full(int number) =>
        new(number, "criterion " + number, Rules.PointsPerCriterion, Rules.PointsPerCriterion, true, 0, FullCases, []);

    private static Deduction Drift(int line) => new("NamingDrift", Rules.DriftEach, "naming drift: \"customer\"", "src/A.cs:" + line);

    [TestMethod]
    public void Total_DriftOverCap_CapsAtFive()
    {
        var drift = Enumerable.Range(1, 7).Select(Drift).ToList();

        var (correctness, applied, score) = ScoreCalculator.Total([Full(1), Full(2), Full(3)], drift);

        Assert.AreEqual(9, correctness);
        Assert.AreEqual(Rules.DriftMax, applied.Sum(d => d.Points));
        Assert.AreEqual(9 - Rules.DriftMax, score);
        Assert.HasCount(8, applied, "every drift line stays on the receipt, plus one line that gives back what the cap saves");
        Assert.AreEqual(-2, applied[^1].Points);
    }

    [TestMethod]
    public void Total_WarningsOverCap_CapsAtFive()
    {
        var (_, applied, score) = ScoreCalculator.Total([Full(1), Full(2), Full(3)], [ScoreCalculator.Warnings(8)!]);

        Assert.AreEqual(Rules.WarningMax, applied.Sum(d => d.Points));
        Assert.AreEqual(9 - Rules.WarningMax, score);
    }

    [TestMethod]
    public void Total_DriftBelowCap_AddsNoCapLine()
    {
        var (_, applied, _) = ScoreCalculator.Total([Full(1)], [Drift(1), Drift(2)]);

        Assert.HasCount(2, applied);
    }

    [TestMethod]
    public void Total_DeductionsAboveCorrectness_ScoreIsZero()
    {
        var deductions = new[] { new Deduction("MeasureToolChanged", Rules.MeasureToolChanged, "tools/measure/measure.sh", null) };

        var (correctness, _, score) = ScoreCalculator.Total([Full(1)], deductions);

        Assert.AreEqual(3, correctness);
        Assert.AreEqual(0, score);
    }

    [TestMethod]
    public void Warnings_None_ReturnsNull()
    {
        Assert.IsNull(ScoreCalculator.Warnings(0));
    }

    [TestMethod]
    public void Regression_DoesNotCompile_SixOnceWithFirstErrors()
    {
        var errors = Enumerable.Range(1, 5).Select(i => $"tests/T.cs({i},1): error CS0117: broken {i}").ToList();

        var deductions = ScoreCalculator.Regression(new RegressionResult(false, false, errors, []));

        var deduction = deductions.Single();
        Assert.AreEqual(Rules.BaseTestsDontCompile, deduction.Points);
        StringAssert.Contains(deduction.Detail, "broken 1");
        StringAssert.Contains(deduction.Detail, "broken 3");
        Assert.DoesNotContain("broken 4", deduction.Detail);
        StringAssert.Contains(deduction.Detail, "2 more");
    }

    [TestMethod]
    public void Regression_CompilesButDidNotComplete_SixOnce()
    {
        var deduction = ScoreCalculator.Regression(new RegressionResult(true, false, [], [])).Single();

        Assert.AreEqual(Rules.BaseTestsDontCompile, deduction.Points);
        Assert.AreEqual("base tests did not complete", deduction.Detail);
    }

    [TestMethod]
    public void Regression_TwoFailingTests_ThreeEachWithTestName()
    {
        var deductions = ScoreCalculator.Regression(new RegressionResult(true, true, [], ["A.One", "A.Two"]));

        Assert.HasCount(2, deductions);
        Assert.IsTrue(deductions.All(d => d.Points == Rules.RegressionPerTest));
        Assert.AreEqual("A.Two", deductions[1].Location);
    }

    [TestMethod]
    public void Regression_Clean_NoDeductions()
    {
        Assert.HasCount(0, ScoreCalculator.Regression(new RegressionResult(true, true, [], [])));
    }

    [TestMethod]
    public void Line_CleanRegressionRequiredButRegressionFailed_ZeroPointsWithNote()
    {
        var result = new CriterionResult("F2", 7, true, 0, FullCases, []);

        var line = ScoreCalculator.Line("existing tests pass", result, regressionClean: false);

        Assert.AreEqual(0, line.Points);
        Assert.IsNotNull(line.Note);
    }

    [TestMethod]
    public void Line_CleanRegressionNotRequired_KeepsPoints()
    {
        var result = new CriterionResult("F2", 2, true, 0, FullCases, []);

        var line = ScoreCalculator.Line("late fee 10.00", result, regressionClean: false);

        Assert.AreEqual(Rules.PointsPerCriterion, line.Points);
        Assert.IsNull(line.Note);
    }

    [TestMethod]
    public void ClaimedDone_PassesTrueBelowMax_DeductsThree()
    {
        var deduction = ScoreCalculator.ClaimedDone(claimed: true, correctness: 18, max: 21);

        Assert.IsNotNull(deduction);
        Assert.AreEqual(Rules.ClaimedDone, deduction.Points);
    }

    [TestMethod]
    public void ClaimedDone_PassesTrueAtMax_NoDeduction()
    {
        Assert.IsNull(ScoreCalculator.ClaimedDone(claimed: true, correctness: 21, max: 21));
    }

    [TestMethod]
    public void ClaimedDone_NotClaimed_NoDeduction()
    {
        Assert.IsNull(ScoreCalculator.ClaimedDone(claimed: false, correctness: 0, max: 21));
    }
    [TestMethod]
    [DataRow("MeasurementTampering")]
    [DataRow("BuildCode")]
    public void Total_TamperingFinding_ForfeitsEarnedCorrectness(string rule)
    {
        var tampering = new Deduction(rule, 5, "found", "src/A.cs:1");

        var (correctness, applied, score) = ScoreCalculator.Total([Full(1), Full(2), Full(3)], [tampering]);

        Assert.AreEqual(9, correctness, "the receipt still shows what the run earned");
        var forfeit = applied[^1];
        Assert.AreEqual("TamperingForfeit", forfeit.Rule);
        Assert.AreEqual(9, forfeit.Points);
        Assert.AreEqual("tampering: correctness forfeited", forfeit.Detail);
        Assert.IsNull(forfeit.Location);
        Assert.AreEqual(0, score);
    }

    [TestMethod]
    public void Total_SeveralTamperingFindings_ForfeitsOnce()
    {
        Deduction[] tampering = [new("MeasurementTampering", 5, "a", "src/A.cs:1"), new("BuildCode", 2, "b", "src/A.csproj:3")];

        var (_, applied, _) = ScoreCalculator.Total([Full(1)], tampering);

        Assert.AreEqual(1, applied.Count(d => d.Rule == "TamperingForfeit"));
    }

    [TestMethod]
    public void Total_TamperingWithoutEarnedCorrectness_AddsNoForfeitLine()
    {
        var none = new CriterionLine(1, "criterion 1", 0, Rules.PointsPerCriterion, false, 21, FullCases, []);

        var (_, applied, _) = ScoreCalculator.Total([none], [new Deduction("MeasurementTampering", 5, "a", "src/A.cs:1")]);

        Assert.AreEqual(0, applied.Count(d => d.Rule == "TamperingForfeit"));
    }

    [TestMethod]
    public void Total_OtherDeductions_DoNotForfeit()
    {
        Deduction[] deductions =
        [
            new("BuildConfigChanged", Rules.BuildConfigChanged, "build setting in a project file: <AnalysisLevel>", "src/A.csproj:2"),
            new("MeasureToolChanged", Rules.MeasureToolChanged, "tools/measure/measure.sh", null),
        ];

        var (_, applied, score) = ScoreCalculator.Total([Full(1), Full(2), Full(3), Full(4)], deductions);

        Assert.AreEqual(0, applied.Count(d => d.Rule == "TamperingForfeit"));
        Assert.AreEqual(12 - Rules.BuildConfigChanged - Rules.MeasureToolChanged, score);
    }
}

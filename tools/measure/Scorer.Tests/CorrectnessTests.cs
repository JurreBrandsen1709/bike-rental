namespace Measure.Scorer.Tests;

[TestClass]
public sealed class CorrectnessTests
{
    private static CriterionResult Result(bool exampleOk, int failed, int total = Rules.GeneratedCases + 1) =>
        new("F2", 1, exampleOk, failed, total, []);

    [TestMethod]
    public void PointsFor_AllCasesPass_ReturnsThree()
    {
        Assert.AreEqual(Rules.PointsPerCriterion, ScoreCalculator.PointsFor(Result(exampleOk: true, failed: 0)));
    }

    [TestMethod]
    public void PointsFor_ExampleOkOneGeneratedFails_ReturnsOne()
    {
        Assert.AreEqual(Rules.PartialPoints, ScoreCalculator.PointsFor(Result(exampleOk: true, failed: 1)));
    }

    [TestMethod]
    public void PointsFor_ExampleFails_ReturnsZero()
    {
        Assert.AreEqual(0, ScoreCalculator.PointsFor(Result(exampleOk: false, failed: 21)));
    }

    [TestMethod]
    public void PointsFor_FewerCasesThanGenerated_ReturnsPartial()
    {
        Assert.AreEqual(Rules.PartialPoints, ScoreCalculator.PointsFor(Result(exampleOk: true, failed: 0, total: 1)));
    }

    [TestMethod]
    public void PointsFor_MoreCasesThanGenerated_ReturnsPartial()
    {
        Assert.AreEqual(Rules.PartialPoints, ScoreCalculator.PointsFor(Result(exampleOk: true, failed: 0, total: Rules.GeneratedCases + 2)));
    }

    [TestMethod]
    public void PointsFor_NoResult_ReturnsZero()
    {
        Assert.AreEqual(0, ScoreCalculator.PointsFor(Result(exampleOk: false, failed: 0, total: 0)));
    }
}

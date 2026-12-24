namespace Measure.Scorer.Tests;

[TestClass]
public sealed class CorrectnessTests
{
    private static CriterionResult Result(bool exampleOk, int failed) =>
        new("F2", 1, exampleOk, failed, Rules.GeneratedCases + 1, []);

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
}

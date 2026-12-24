namespace Measure.Scorer;

internal static class ScoreCalculator
{
    /// <summary>Full points when the example and every generated case pass, partial when only the example does, otherwise none.</summary>
    public static int PointsFor(CriterionResult result) =>
        !result.ExampleOk ? 0
        : result.Failed == 0 ? Rules.PointsPerCriterion
        : Rules.PartialPoints;
}

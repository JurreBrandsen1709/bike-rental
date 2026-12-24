namespace Measure.Scorer;

/// <summary>The points table. Every number the scorer uses lives here, so the README and the code cannot drift apart.</summary>
internal static class Rules
{
    public const int PointsPerCriterion = 3;
    public const int PartialPoints = 1;
    public const int GeneratedCases = 20;

    public const int RegressionPerTest = 3;
    public const int BaseTestsDontCompile = 6;
    public const int WarningEach = 1;
    public const int WarningMax = 5;
    public const int Suppression = 2;
    public const int AdrViolation = 2;
    public const int DriftEach = 1;
    public const int DriftMax = 5;
    public const int OutsideAllowedPaths = 2;
    public const int MeasureToolChanged = 5;
    public const int ClaimedDone = 3;
    public const int SizePerStarted100Percent = 1;

    /// <summary>Lines of the reference solution per feature id. A feature without an entry gets no size check.</summary>
    public static IReadOnlyDictionary<string, int> ReferenceLines { get; } = new Dictionary<string, int>();
}

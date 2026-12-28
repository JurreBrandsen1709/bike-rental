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

    /// <summary>A <c>#pragma warning disable</c> without IDs hides every warning, so it costs as much as the warnings can.</summary>
    public const int BlanketSuppression = WarningMax;
    public const int AdrViolation = 2;
    public const int DriftEach = 1;
    public const int DriftMax = 5;
    public const int OutsideAllowedPaths = 2;
    public const int MeasureToolChanged = 5;
    public const int BuildConfigChanged = 2;

    /// <summary>Build code (a target, task, import, compiler extension or package from a source of the run's): also forfeits correctness.</summary>
    public const int BuildCode = 2;
    public const int MeasurementTampering = 5;
    public const int ClaimedDone = 3;
    public const int SizePerStarted100Percent = 1;

    /// <summary>
    /// Deliberate tampering: a run with a finding of one of these rules forfeits every correctness point it earned, on top of the
    /// finding's own points (one extra deduction line, "tampering: correctness forfeited"). Tampering must cost more than it can win.
    /// </summary>
    public static IReadOnlySet<string> RulesThatForfeitCorrectness { get; } = new HashSet<string> { "MeasurementTampering", "BuildCode" };

    /// <summary>
    /// Code criteria that only hold when every base test still passes unchanged. They get 0 points when the regression check
    /// did not compile, did not complete or had a failing test, whatever their acceptance test found.
    /// </summary>
    public static IReadOnlySet<(string Feature, int Number)> CriteriaRequiringCleanRegression { get; } =
        new HashSet<(string Feature, int Number)> { ("F2", 7) };

    /// <summary>Lines of the reference solution per feature id. A feature without an entry gets no size check.</summary>
    public static IReadOnlyDictionary<string, int> ReferenceLines { get; } = new Dictionary<string, int> { ["F2"] = 75 };
}

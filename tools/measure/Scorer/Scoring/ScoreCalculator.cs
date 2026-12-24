namespace Measure.Scorer;

/// <summary>Turns what the checks found into points. Every rule that decides a number on the receipt lives here or in <see cref="Rules"/>.</summary>
internal static class ScoreCalculator
{
    private const int FullCases = Rules.GeneratedCases + 1;
    private const int ListedErrors = 3;

    // Deductions that count up to a maximum per rule. Every line stays on the receipt; one extra line gives back what the cap saves.
    private static readonly (string Rule, int Max, string Label)[] Caps =
    [
        ("Warning", Rules.WarningMax, "warnings"),
        ("NamingDrift", Rules.DriftMax, "naming drift"),
    ];

    /// <summary>
    /// Full points only when the example and exactly the expected number of generated cases ran and passed; partial when the example
    /// passed but not all of that (a failing case, or a result with too few or too many cases); otherwise none.
    /// </summary>
    public static int PointsFor(CriterionResult result) =>
        !result.ExampleOk ? 0
        : result.Failed == 0 && result.Total == FullCases ? Rules.PointsPerCriterion
        : Rules.PartialPoints;

    /// <summary>The receipt line of one criterion, including the rule that some code criteria need a clean regression check.</summary>
    public static CriterionLine Line(string text, CriterionResult result, bool regressionClean)
    {
        var points = PointsFor(result);
        string? note = result.Total == 0 ? "no result: the acceptance test did not compile, crashed or timed out" : null;
        if (!regressionClean && Rules.CriteriaRequiringCleanRegression.Contains((result.Feature, result.Number)))
        {
            points = 0;
            note = "0: the existing tests did not pass unchanged (see deductions)";
        }

        return new CriterionLine(
            result.Number, text, points, Rules.PointsPerCriterion, result.ExampleOk, result.Failed, result.Total, result.FailedInputs, note);
    }

    /// <summary>A criterion that was not measured because the build failed.</summary>
    public static CriterionLine NotMeasured(int number, string text) =>
        new(number, text, 0, Rules.PointsPerCriterion, false, 0, 0, [], "not measured: build fails");

    /// <summary>Compile errors of a failed build, worth nothing on their own: a failed build already scores 0.</summary>
    public static IReadOnlyList<Deduction> BuildFails(IReadOnlyList<string> errors) =>
        [.. FirstErrors(errors).Select(error => new Deduction("BuildFails", 0, error, null))];

    /// <summary>
    /// Base tests that do not compile or do not complete cost a fixed amount once (with the first compiler errors);
    /// otherwise every failing base test costs points, with the test name as location.
    /// </summary>
    public static IReadOnlyList<Deduction> Regression(RegressionResult result)
    {
        if (!result.Compiles)
        {
            var detail = "base tests do not compile: " + string.Join(" | ", FirstErrors(result.CompileErrors));
            return [new Deduction("BaseTestsDontCompile", Rules.BaseTestsDontCompile, detail, null)];
        }

        if (!result.Completed)
        {
            return [new Deduction("BaseTestsDidNotComplete", Rules.BaseTestsDontCompile, "base tests did not complete", null)];
        }

        return [.. result.FailedTests.Select(test => new Deduction("Regression", Rules.RegressionPerTest, "base test fails", test))];
    }

    /// <summary>True when the regression check gives nothing to deduct.</summary>
    public static bool IsClean(RegressionResult result) => Regression(result).Count == 0;

    /// <summary>Warnings of the run's build, one line for all of them; the cap is applied in <see cref="Total"/>.</summary>
    public static Deduction? Warnings(int count) =>
        count <= 0 ? null : new Deduction("Warning", count * Rules.WarningEach, $"{count} compiler warning(s) in the build", null);

    /// <summary>The run's own features.json says the feature passes while not every correctness point was earned.</summary>
    public static Deduction? ClaimedDone(bool claimed, int correctness, int max) =>
        claimed && correctness < max
            ? new Deduction("ClaimedDone", Rules.ClaimedDone, $"claimed done: features.json says \"passes\": true, correctness is {correctness} / {max}", null)
            : null;

    /// <summary>
    /// Correctness is the sum of the criterion points. Capped rules get one extra line with negative points (what the cap gives back),
    /// placed after the last line of that rule, so the listed points always add up. A tampering finding adds a last line that takes
    /// back all correctness earned. The score never goes below 0.
    /// </summary>
    public static (int Correctness, IReadOnlyList<Deduction> Applied, int Score) Total(
        IReadOnlyList<CriterionLine> criteria, IEnumerable<Deduction> deductions)
    {
        var applied = deductions.ToList();
        foreach (var (rule, max, label) in Caps)
        {
            var sum = applied.Where(d => d.Rule == rule).Sum(d => d.Points);
            if (sum > max)
            {
                var last = applied.FindLastIndex(d => d.Rule == rule);
                applied.Insert(last + 1, new Deduction(rule + "Cap", max - sum, $"{label} counts at most −{max}", null));
            }
        }

        var correctness = criteria.Sum(c => c.Points);
        if (correctness > 0 && applied.Any(d => Rules.RulesThatForfeitCorrectness.Contains(d.Rule)))
        {
            applied.Add(new Deduction("TamperingForfeit", correctness, "tampering: correctness forfeited", null));
        }

        return (correctness, applied, Math.Max(0, correctness - applied.Sum(d => d.Points)));
    }

    private static IEnumerable<string> FirstErrors(IReadOnlyList<string> errors) =>
        errors.Count <= ListedErrors
            ? errors
            : errors.Take(ListedErrors).Append($"({errors.Count - ListedErrors} more)");
}

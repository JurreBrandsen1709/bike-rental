namespace Measure.Scorer.Tests;

/// <summary>Receipts to render, store and compare in tests. Hashes are 40 characters like real ones.</summary>
internal static class SampleReceipts
{
    internal const string Tree = "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678";
    internal const string Start = "9f8e7d6c5b4a39281706f5e4d3c2b1a098765432";

    internal static CriterionLine Full(int number) =>
        new(number, $"Given criterion {number}, then it holds", Rules.PointsPerCriterion, Rules.PointsPerCriterion, true, 0, Rules.GeneratedCases + 1, []);

    /// <summary>F2 with AC1 full and AC4 partial (example ok, 6 of 20 generated cases wrong), one drift deduction.</summary>
    internal static Receipt Partial(bool official = true) => new(
        Feature: "F2",
        Title: "Late fee for long rentals",
        RunTree: Tree,
        StartCommit: Start,
        ScorerCommit: "3c4d5e6",
        Seed: 48213,
        Official: official,
        EarlierMeasurements: 0,
        BuildOk: true,
        Warnings: 0,
        Tests: new TestSummary(22, 0, 22, []),
        BaseTestCount: 15,
        LinesAdded: 64,
        LinesRemoved: 3,
        Budget: 140,
        Criteria:
        [
            Full(1),
            new CriterionLine(4, "Given a rental returned 48 hours and 1 minute after its start, then LateFee is 20.00", Rules.PartialPoints,
                Rules.PointsPerCriterion, true, 6, Rules.GeneratedCases + 1, ["(start 2026-05-01 10:00, 2881 min) -> AssertFailedException: secret value 777"]),
        ],
        Deductions: [new Deduction("NamingDrift", 1, "naming drift: \"customer\"", "src/BikeRental.Domain/Rental.cs:41")],
        Correctness: 4,
        CorrectnessMax: 6,
        Score: 3);
}

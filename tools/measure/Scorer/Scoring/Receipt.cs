using System.Text.Json;

namespace Measure.Scorer;

/// <summary>
/// One criterion on the receipt. <paramref name="Text"/> is the public text from features.json; <paramref name="FailedInputs"/> may hold
/// generated values and is only printed when the student asked for a seed. <paramref name="Note"/> explains points that the case counts
/// alone do not (no result, a clean regression check required).
/// </summary>
internal sealed record CriterionLine(
    int Number,
    string Text,
    int Points,
    int Max,
    bool ExampleOk,
    int Failed,
    int Total,
    IReadOnlyList<string> FailedInputs,
    string? Note = null);

/// <summary>The official measurement of the run: its score (null when the log does not have it) and the tree it measured.</summary>
internal sealed record OfficialResult(int? Score, int? Max, string RunTree);

/// <summary>
/// Everything one measurement found. Stored as JSON (log, official result) and rendered as Markdown. <paramref name="Notes"/> are
/// facts about the run that cost nothing but explain the receipt (a missing result ref, a moved start); <paramref name="ExplicitSeed"/>
/// marks a measurement with --seed, which never counts. <paramref name="ScorerRef"/> names the ref the wrapper took the scorer from.
/// <paramref name="OfficialResult"/> is the result that counts, on a receipt that does not.
/// </summary>
internal sealed record Receipt(
    string Feature,
    string Title,
    string RunTree,
    string StartCommit,
    string ScorerCommit,
    int Seed,
    bool Official,
    int EarlierMeasurements,
    bool BuildOk,
    int Warnings,
    TestSummary? Tests,
    int BaseTestCount,
    int LinesAdded,
    int LinesRemoved,
    int? Budget,
    IReadOnlyList<CriterionLine> Criteria,
    IReadOnlyList<Deduction> Deductions,
    int Correctness,
    int CorrectnessMax,
    int Score,
    IReadOnlyList<string>? Notes = null,
    bool ExplicitSeed = false,
    string? ScorerRef = null,
    OfficialResult? OfficialResult = null)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static Receipt FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Receipt>(json, Options) ?? throw new ScorerException("The receipt is empty.");
        }
        catch (JsonException ex)
        {
            throw new ScorerException("Not a receipt: " + ex.Message);
        }
    }
}

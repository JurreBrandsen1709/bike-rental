namespace Measure.Scorer;

/// <summary>
/// What the acceptance tests found for one criterion; the JSON file <c>&lt;feature&gt;-AC&lt;number&gt;.json</c> in camelCase.
/// <paramref name="Total"/> counts the example plus the generated cases, <paramref name="Failed"/> every case that failed,
/// <paramref name="FailedInputs"/> says which and why. The Acceptance project writes the same shape (Criterion.cs).
/// </summary>
internal sealed record CriterionResult(string Feature, int Number, bool ExampleOk, int Failed, int Total, IReadOnlyList<string> FailedInputs);

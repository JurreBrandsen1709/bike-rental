namespace Measure.Scorer;

/// <summary>One line on the receipt: which rule, how many points it costs (positive), what exactly was found and where.</summary>
internal sealed record Deduction(string Rule, int Points, string Detail, string? Location);

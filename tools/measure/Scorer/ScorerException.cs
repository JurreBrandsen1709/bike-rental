namespace Measure.Scorer;

/// <summary>A failure the student can act on (a dirty working folder, a failing git call). The message is shown as is.</summary>
internal sealed class ScorerException(string message) : Exception(message);

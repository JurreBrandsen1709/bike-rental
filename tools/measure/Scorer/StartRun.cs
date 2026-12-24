namespace Measure.Scorer;

/// <summary>
/// Records where a run of a feature begins. Two starts need --force, because they would let a run escape or redo its receipt:
/// replacing a start that was never measured, and starting again from a commit that already has an official result for the feature.
/// The start event is logged either way, and the next receipt says what happened.
/// </summary>
internal sealed class StartRun(GitClient git, RunLog log, TextWriter output)
{
    public void Run(StartCommand command)
    {
        var feature = command.Feature;

        // The log is authoritative: the start ref is a plain ref that can be moved or deleted by hand.
        var previous = log.LatestStart(feature) ?? git.ReadStart(feature);
        var target = git.ResolveCommit(command.At ?? "HEAD");
        var replacesUnmeasured = previous is not null && previous != target && !log.HasOfficial(feature, previous);
        if (!command.Force)
        {
            if (replacesUnmeasured)
            {
                throw new ScorerException(
                    $"{feature} already has a start ({Short(previous!)}) that was never measured. " +
                    $"Measure that run first (measure.sh {feature}), or run start with --force; the next receipt will say so.");
            }

            if (log.HasAnyOfficial(feature, target))
            {
                throw new ScorerException(
                    $"{feature} at {Short(target)} already has an official result. Starting there again begins a repeat run; " +
                    "run start with --force, and the next receipt will list the earlier results.");
            }
        }

        var start = git.RecordStart(feature, command.At);
        log.AppendStart(feature, start, previous, command.Force, replacesUnmeasured);
        output.WriteLine($"Start for {feature} recorded at {git.ShortHash(start)}");
    }

    private static string Short(string hash) => hash.Length <= 7 ? hash : hash[..7];
}

namespace Measure.Scorer;

/// <summary>
/// Records where a run of a feature begins. Replacing a start that was never measured would let a run escape its own receipt, so that
/// needs --force; the start event is logged either way, and the next receipt says when an unmeasured run was skipped.
/// </summary>
internal sealed class StartRun(GitClient git, RunLog log, TextWriter output)
{
    public void Run(StartCommand command)
    {
        var previous = git.ReadStart(command.Feature);
        var target = git.ResolveCommit(command.At ?? "HEAD");
        var replacesUnmeasured = previous is not null && previous != target && !log.HasOfficial(command.Feature, previous);
        if (replacesUnmeasured && !command.Force)
        {
            throw new ScorerException(
                $"{command.Feature} already has a start ({git.ShortHash(previous!)}) that was never measured. " +
                $"Measure that run first (measure.sh {command.Feature}), or run start with --force; the next receipt will say so.");
        }

        var start = git.RecordStart(command.Feature, command.At);
        log.AppendStart(command.Feature, start, previous, command.Force, replacesUnmeasured);
        output.WriteLine($"Start for {command.Feature} recorded at {git.ShortHash(start)}");
    }
}

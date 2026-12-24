using System.Globalization;

namespace Measure.Scorer;

/// <summary>
/// Records where a run of a feature begins. Two starts need --force, because they would let a run escape or redo its receipt:
/// replacing a run that has no official measurement (it has measurements, such as seed peeks, or it began at another commit and was
/// never measured), and starting again from a commit that already has an official result for the feature.
/// The start event is logged either way, and the next receipt says what happened.
/// </summary>
internal sealed class StartRun(GitClient git, RunLog log, TextWriter output)
{
    public void Run(StartCommand command)
    {
        var feature = command.Feature;
        if (command.ScorerDir is not null)
        {
            RequireKnownFeature(command.ScorerDir, feature);
        }

        // The log is authoritative: the start ref is a plain ref that can be moved or deleted by hand.
        var previous = log.LatestStart(feature) ?? git.ReadStart(feature);
        var target = git.ResolveCommit(command.At ?? "HEAD");
        // A run with measurements but no official one (seed peeks) is replaced even from the same commit: a new start resets the count
        // of earlier measurements. A run without measurements only matters when the start moves to another commit.
        var measurements = log.MeasurementsInCurrentRun(feature);
        var replacesUnmeasured = previous is not null && (measurements > 0
            ? !log.HasOfficialEntry(feature)
            : previous != target && !log.HasOfficial(feature, previous));
        if (!command.Force)
        {
            if (replacesUnmeasured && measurements > 0)
            {
                throw new ScorerException(
                    $"{feature}'s current run (start {Short(previous!)}) has {Plural(measurements, "measurement")} but no official one. " +
                    $"Measure that run first (measure.sh {feature}), or run start with --force; the next receipt will say so.");
            }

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
        log.AppendStart(feature, start, previous, command.Force, replacesUnmeasured, measurements);
        output.WriteLine($"Start for {feature} recorded at {git.ShortHash(start)}");
    }

    // Ids match exactly, as measure matches them: "f2" is not F2.
    private static void RequireKnownFeature(string scorerDir, string feature)
    {
        var catalog = Path.Combine(scorerDir, "features.json");
        if (!File.Exists(catalog))
        {
            throw new ScorerException($"The scorer folder has no features.json: {catalog}");
        }

        if (FeatureCatalog.Find(File.ReadAllText(catalog), feature) is null)
        {
            throw new ScorerException($"Unknown feature '{feature}' in the scorer's features.json.");
        }
    }

    private static string Short(string hash) => hash.Length <= 7 ? hash : hash[..7];

    internal static string Plural(int count, string noun) =>
        $"{count.ToString(CultureInfo.InvariantCulture)} {noun}{(count == 1 ? string.Empty : "s")}";
}

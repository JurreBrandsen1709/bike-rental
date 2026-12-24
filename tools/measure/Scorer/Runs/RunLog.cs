using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Measure.Scorer;

/// <summary>
/// Remembers runs: an append-only log of start events and measurements plus a JSON file per receipt under
/// &lt;home&gt;/.bike-rental-measure/, and the official (first) receipt of a run as a git object behind refs/measure/result/&lt;feature&gt;.
/// A run is a feature and its start commit, from the latest start event for that pair on; earlier lines belong to an earlier run.
/// </summary>
internal sealed class RunLog(string home, GitClient git)
{
    private const string MeasurementKind = "measurement";
    private const string StartKind = "start";

    private static readonly JsonSerializerOptions LogOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private string Folder => Path.Combine(home, ".bike-rental-measure");

    private string LogFile => Path.Combine(Folder, "log.jsonl");

    /// <summary>Adds the measurement to the log and writes the receipt next to it. Returns the path of the receipt file.</summary>
    public string Append(Receipt receipt)
    {
        var receipts = Path.Combine(Folder, "receipts");
        Directory.CreateDirectory(receipts);
        var now = DateTimeOffset.UtcNow;
        var name = $"{receipt.Feature}-{Short(receipt.RunTree)}-{now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}";
        var path = Path.Combine(receipts, name + ".json");
        for (var n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(receipts, $"{name}-{n.ToString(CultureInfo.InvariantCulture)}.json");
        }

        File.WriteAllText(path, receipt.ToJson());
        Write(new LogEntry(MeasurementKind, now, receipt.Feature, receipt.StartCommit)
        {
            Tree = receipt.RunTree,
            Score = receipt.Score,
            Max = receipt.CorrectnessMax,
            Official = receipt.Official,
            ExplicitSeed = receipt.ExplicitSeed,
            ScorerCommit = receipt.ScorerCommit,
            Seed = receipt.Seed,
            Receipt = path,
        });
        return path;
    }

    /// <summary>Records that <paramref name="start"/> became the start of <paramref name="feature"/>, replacing <paramref name="previous"/>.</summary>
    public void AppendStart(string feature, string start, string? previous, bool forced, bool replacedUnmeasured)
    {
        Directory.CreateDirectory(Folder);
        Write(new LogEntry(StartKind, DateTimeOffset.UtcNow, feature, start)
        {
            Previous = previous,
            Forced = forced,
            ReplacedUnmeasured = replacedUnmeasured,
        });
    }

    /// <summary>Earlier measurements of the current run whose code differed from <paramref name="tree"/>.</summary>
    public int CountEarlier(string feature, string start, string tree) =>
        CurrentRun(feature, start).Count(entry => entry.Kind == MeasurementKind && entry.Tree != tree);

    /// <summary>The log has an official measurement for the current run (also when the result ref has gone).</summary>
    public bool HasOfficialEntry(string feature, string start) =>
        CurrentRun(feature, start).Any(entry => IsOfficial(entry, feature, start));

    /// <summary>The current run has an official result, by its result ref or by the log.</summary>
    public bool HasOfficial(string feature, string start) => TryReadOfficial(feature, start, out _) || HasOfficialEntry(feature, start);

    /// <summary>The start that the current run's start replaced, when that one was never measured; otherwise null.</summary>
    public string? UnmeasuredPreviousStart(string feature, string start)
    {
        var started = Entries().LastOrDefault(entry => IsStartOf(entry, feature, start));
        return started is { ReplacedUnmeasured: true } ? started.Previous : null;
    }

    /// <summary>The start of the feature's latest start event, or null when the log has none.</summary>
    public string? LatestStart(string feature) =>
        Entries().LastOrDefault(entry => entry.Kind == StartKind && entry.Feature == feature)?.Start;

    /// <summary>Scores of the official measurements of earlier runs from this same start, oldest first.</summary>
    public IReadOnlyList<(int Score, int Max)> PreviousOfficialRuns(string feature, string start)
    {
        var entries = Entries();
        var begin = entries.FindLastIndex(entry => IsStartOf(entry, feature, start));
        return [.. entries.Take(Math.Max(begin, 0)).Where(entry => IsOfficial(entry, feature, start)).Select(entry => (entry.Score ?? 0, entry.Max ?? 0))];
    }

    /// <summary>Any run from this start, current or earlier, has an official result (by the log or the result ref).</summary>
    public bool HasAnyOfficial(string feature, string start) =>
        TryReadOfficial(feature, start, out _) || Entries().Any(entry => IsOfficial(entry, feature, start));

    /// <summary>The official receipt of the run that began at <paramref name="start"/>, if its result ref holds one.</summary>
    public bool TryReadOfficial(string feature, string start, out Receipt? receipt)
    {
        receipt = null;
        var json = git.ReadResult(feature);
        if (json is null)
        {
            return false;
        }

        try
        {
            var stored = Receipt.FromJson(json);
            if (stored.Feature == feature && stored.StartCommit == start)
            {
                receipt = stored;
            }
        }
        catch (ScorerException)
        {
            // An unreadable result counts as missing; the log still knows whether the run had an official measurement.
        }

        return receipt is not null;
    }

    public void SaveOfficial(Receipt receipt) => git.WriteResult(receipt.Feature, receipt.ToJson());

    private static bool IsOfficial(LogEntry entry, string feature, string start) =>
        entry.Kind == MeasurementKind && entry.Official == true && entry.Feature == feature && entry.Start == start;

    private static bool IsStartOf(LogEntry entry, string feature, string start) =>
        entry.Kind == StartKind && entry.Feature == feature && entry.Start == start;

    // The lines of this feature and start after its latest start event (all of them when it has none, as with a log from before start events).
    private IEnumerable<LogEntry> CurrentRun(string feature, string start)
    {
        var entries = Entries();
        var begin = entries.FindLastIndex(entry => IsStartOf(entry, feature, start)) + 1;
        return entries.Skip(begin).Where(entry => entry.Feature == feature && entry.Start == start);
    }

    private List<LogEntry> Entries() =>
        File.Exists(LogFile) ? [.. File.ReadLines(LogFile).Select(Parse).OfType<LogEntry>()] : [];

    private void Write(LogEntry entry) => File.AppendAllText(LogFile, JsonSerializer.Serialize(entry, LogOptions) + "\n");

    private static LogEntry? Parse(string line)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<LogEntry>(line, LogOptions);
            return entry is null ? null : entry with { Kind = entry.Kind ?? MeasurementKind };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Short(string hash) => hash.Length <= 7 ? hash : hash[..7];

    /// <summary>One log line: a start event or a measurement. Fields that do not apply to the kind stay out of the JSON.</summary>
    private sealed record LogEntry(string? Kind, DateTimeOffset Time, string Feature, string Start)
    {
        public string? Tree { get; init; }

        public int? Score { get; init; }

        public int? Max { get; init; }

        public bool? Official { get; init; }

        public bool? ExplicitSeed { get; init; }

        public string? ScorerCommit { get; init; }

        public int? Seed { get; init; }

        public string? Receipt { get; init; }

        public string? Previous { get; init; }

        public bool? Forced { get; init; }

        public bool? ReplacedUnmeasured { get; init; }
    }
}

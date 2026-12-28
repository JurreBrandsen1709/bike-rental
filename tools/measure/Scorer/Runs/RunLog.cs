using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Measure.Scorer;

/// <summary>
/// Remembers runs: an append-only log of start events and measurements plus a JSON file per receipt under
/// &lt;home&gt;/.bike-rental-measure/, and the official (first) receipt of a run as a git object behind refs/measure/result/&lt;feature&gt;.
/// A run of a feature lasts from its latest start event to the next; the log, not the start ref, is authoritative for that.
/// </summary>
internal sealed class RunLog(string home, GitClient git)
{
    private const string MeasurementKind = "measurement";
    private const string StartKind = "start";

    private static readonly JsonSerializerOptions LogOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The folder that holds the log and the receipts.</summary>
    public string Folder => Path.Combine(home, ".bike-rental-measure");

    /// <summary>True when the log lives in the user's home folder, where every measurement of this machine goes.</summary>
    public bool InDefaultHome =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(home)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))),
            OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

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

    /// <summary>
    /// Records that <paramref name="start"/> became the start of <paramref name="feature"/>, replacing <paramref name="previous"/>.
    /// <paramref name="replacedMeasurements"/> is the number of measurements in the run it replaced without an official one.
    /// </summary>
    public void AppendStart(string feature, string start, string? previous, bool forced, bool replacedUnmeasured, int replacedMeasurements = 0)
    {
        Directory.CreateDirectory(Folder);
        Write(new LogEntry(StartKind, DateTimeOffset.UtcNow, feature, start)
        {
            Previous = previous,
            Forced = forced,
            ReplacedUnmeasured = replacedUnmeasured,
            Measurements = replacedUnmeasured ? replacedMeasurements : null,
        });
    }

    /// <summary>All measurements of the feature's current run (since its latest start event), official or not, seeds included.</summary>
    public int MeasurementsInCurrentRun(string feature) => CurrentRun(feature).Count();

    /// <summary>Earlier measurements of the current run whose code differed from <paramref name="tree"/>.</summary>
    public int CountEarlier(string feature, string tree) =>
        CurrentRun(feature).Count(entry => entry.Tree != tree);

    /// <summary>The log has an official measurement for the current run of the feature (also when the result ref has gone).</summary>
    public bool HasOfficialEntry(string feature) => CurrentRun(feature).Any(entry => entry.Official == true);

    /// <summary>
    /// The result ref holds an official receipt for <paramref name="start"/> (from any run that began there, not only the current one),
    /// or the log has an official measurement in the feature's current run, whatever start that measurement names.
    /// </summary>
    public bool HasOfficial(string feature, string start) => TryReadOfficial(feature, start, out _) || HasOfficialEntry(feature);

    /// <summary>The official measurement of the feature's current run according to the log, or null.</summary>
    public OfficialResult? CurrentOfficial(string feature) =>
        CurrentRun(feature).FirstOrDefault(entry => entry.Official == true) is { Tree: { } tree } entry
            ? entry is { Score: { } score, Max: { } max } ? new OfficialResult(score, max, tree) : new OfficialResult(null, null, tree)
            : null;

    /// <summary>The start of the feature's latest start event, or null when the log has none.</summary>
    public string? LatestStart(string feature) => LatestStartEvent(feature)?.Start;

    /// <summary>The feature's latest start was made with --force.</summary>
    public bool StartForced(string feature) => LatestStartEvent(feature)?.Forced == true;

    /// <summary>
    /// The run that the feature's latest start replaced without an official measurement (its start and how many measurements it had);
    /// otherwise null.
    /// </summary>
    public (string Start, int Measurements)? UnmeasuredPreviousRun(string feature) =>
        LatestStartEvent(feature) is { ReplacedUnmeasured: true, Previous: { } previous } started
            ? (previous, started.Measurements ?? 0)
            : null;

    /// <summary>Scores of the official measurements of the feature's earlier runs (any start), oldest first.</summary>
    public IReadOnlyList<(int Score, int Max)> EarlierOfficialRuns(string feature)
    {
        var entries = Entries();
        var begin = LatestStartIndex(entries, feature);
        return
        [
            .. entries.Take(Math.Max(begin, 0))
                .Where(entry => entry.Kind == MeasurementKind && entry.Feature == feature && entry.Official == true)
                .Select(entry => (entry.Score ?? 0, entry.Max ?? 0)),
        ];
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

    private static int LatestStartIndex(List<LogEntry> entries, string feature) =>
        entries.FindLastIndex(entry => entry.Kind == StartKind && entry.Feature == feature);

    private LogEntry? LatestStartEvent(string feature)
    {
        var entries = Entries();
        var index = LatestStartIndex(entries, feature);
        return index < 0 ? null : entries[index];
    }

    // The feature's measurements since its latest start event, whatever start they name: the log, not the movable start ref, says
    // which run a measurement belongs to. Without any start event (a log from before start events) that is all of them.
    private IEnumerable<LogEntry> CurrentRun(string feature)
    {
        var entries = Entries();
        return entries.Skip(LatestStartIndex(entries, feature) + 1)
            .Where(entry => entry.Kind == MeasurementKind && entry.Feature == feature);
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

        public int? Measurements { get; init; }
    }
}

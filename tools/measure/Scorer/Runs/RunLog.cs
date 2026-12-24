using System.Globalization;
using System.Text.Json;

namespace Measure.Scorer;

/// <summary>
/// Remembers measurements: an append-only log and a JSON file per receipt under &lt;home&gt;/.bike-rental-measure/, and the official
/// (first) receipt of a run as a git object behind refs/measure/result/&lt;feature&gt; in the student's repository.
/// </summary>
internal sealed class RunLog(string home, GitClient git)
{
    private static readonly JsonSerializerOptions LogOptions = new(JsonSerializerDefaults.Web);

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
        var entry = new LogEntry(
            now, receipt.Feature, receipt.StartCommit, receipt.RunTree, receipt.Score, receipt.CorrectnessMax, receipt.Official, receipt.ScorerCommit, receipt.Seed, path);
        File.AppendAllText(LogFile, JsonSerializer.Serialize(entry, LogOptions) + "\n");
        return path;
    }

    /// <summary>Earlier measurements of the same run (feature and start) whose code differed from <paramref name="tree"/>.</summary>
    public int CountEarlier(string feature, string start, string tree)
    {
        if (!File.Exists(LogFile))
        {
            return 0;
        }

        return File.ReadLines(LogFile)
            .Select(Parse)
            .Count(entry => entry is not null && entry.Feature == feature && entry.Start == start && entry.Tree != tree);
    }

    /// <summary>The official receipt of the run that began at <paramref name="start"/>, if one was saved.</summary>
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
            // An unreadable result counts as none; the next measurement becomes official again.
        }

        return receipt is not null;
    }

    public void SaveOfficial(Receipt receipt) => git.WriteResult(receipt.Feature, receipt.ToJson());

    private static LogEntry? Parse(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<LogEntry>(line, LogOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Short(string hash) => hash.Length <= 7 ? hash : hash[..7];

    private sealed record LogEntry(
        DateTimeOffset Time, string Feature, string Start, string Tree, int Score, int Max, bool Official, string ScorerCommit, int Seed, string Receipt);
}

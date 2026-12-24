using System.Globalization;
using System.Text;

namespace Measure.Scorer;

/// <summary>
/// Explains why one side scored differently from the other: only the receipt lines that differ, each with its points on both sides and
/// the difference, then the score. Criteria are keyed by number, deductions by rule and location (rule and detail when there is no
/// location); the same key twice in one receipt counts twice. Several receipts per side show how often a line was lost.
/// </summary>
internal static class Comparer
{
    private const string Minus = "−";
    private const string Arrow = " → ";
    private const string Gap = "   ";
    private const string NotCounted = "(includes receipts that didn't count)";
    private const int TextWidth = 60;
    private const int MaxLeftColumn = 100;

    public static Receipt ReadReceipt(string path)
    {
        try
        {
            return Receipt.FromJson(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ScorerException)
        {
            throw new ScorerException($"Can't read receipt {path}: {ex.Message}");
        }
    }

    public static string Compare(IReadOnlyList<Receipt> x, IReadOnlyList<Receipt> y)
    {
        if (x.Count == 0 || y.Count == 0)
        {
            throw new ScorerException("Nothing to compare: each side needs at least one receipt.");
        }

        var first = x[0];
        var other = x.Concat(y).FirstOrDefault(r => r.Feature != first.Feature);
        if (other is not null)
        {
            throw new ScorerException($"Can't compare {first.Feature} with {other.Feature}.");
        }

        var rows = CriterionRows(x, y).Concat(DeductionRows(x, y)).ToList();
        var single = x.Count == 1 && y.Count == 1;
        var avgX = x.Average(r => (double)r.Score);
        var avgY = y.Average(r => (double)r.Score);
        if (rows.Count == 0 && Math.Abs(avgX - avgY) < double.Epsilon)
        {
            return "No differences.\n";
        }

        var text = new StringBuilder();
        var width = Math.Min(MaxLeftColumn, rows.Select(row => row.Left.Length).DefaultIfEmpty(0).Max());
        foreach (var (left, right) in rows)
        {
            text.Append(left.PadRight(width)).Append(Gap).Append(right).Append('\n');
        }

        var max = Math.Max(x.Max(r => r.CorrectnessMax), y.Max(r => r.CorrectnessMax));
        text.Append(single ? "Score: " : "Average score: ");
        text.Append(Number(avgX)).Append('/').Append(max.ToString(CultureInfo.InvariantCulture)).Append(Note(x));
        text.Append(Arrow);
        text.Append(Number(avgY)).Append('/').Append(max.ToString(CultureInfo.InvariantCulture)).Append(Note(y));
        text.Append(" (").Append(Signed(avgY - avgX)).Append(")\n");
        return text.ToString();
    }

    private static string Note(IReadOnlyList<Receipt> side) =>
        side.Any(r => !r.Official || r.ExplicitSeed) ? " " + NotCounted : string.Empty;

    // What one line looks like on each side: the number per receipt (criterion points, or the effect of the deduction on the score),
    // in how many receipts it was found (a lost criterion, a deduction) and how many times (a deduction can occur more than once).
    private sealed record Entry(string Left, string Verb, bool PlainPoints, int[] X, int[] Y, int FoundX, int FoundY, int HitsX, int HitsY);

    private static IEnumerable<(string Left, string Right)> CriterionRows(IReadOnlyList<Receipt> x, IReadOnlyList<Receipt> y)
    {
        var numbers = x.Concat(y).SelectMany(r => r.Criteria).Select(c => c.Number).Distinct().Order();
        foreach (var number in numbers)
        {
            var linesX = x.Select(r => r.Criteria.FirstOrDefault(c => c.Number == number)).ToList();
            var linesY = y.Select(r => r.Criteria.FirstOrDefault(c => c.Number == number)).ToList();
            var text = Shorten(linesX.Concat(linesY).OfType<CriterionLine>().First().Text);
            var lostX = linesX.Count(c => c is null || c.Points < c.Max);
            var lostY = linesY.Count(c => c is null || c.Points < c.Max);
            var entry = new Entry(
                $"AC{number.ToString(CultureInfo.InvariantCulture)} {text}", "lost in", true,
                [.. linesX.Select(c => c?.Points ?? 0)], [.. linesY.Select(c => c?.Points ?? 0)], lostX, lostY, lostX, lostY);
            if (Format(entry) is { } right)
            {
                yield return (entry.Left, right);
            }
        }
    }

    private static IEnumerable<(string Left, string Right)> DeductionRows(IReadOnlyList<Receipt> x, IReadOnlyList<Receipt> y)
    {
        var keys = x.Concat(y).SelectMany(r => r.Deductions).Select(Key).Distinct().ToList();
        foreach (var key in keys)
        {
            var hitsX = x.Select(r => r.Deductions.Where(d => Key(d) == key).ToList()).ToList();
            var hitsY = y.Select(r => r.Deductions.Where(d => Key(d) == key).ToList()).ToList();
            var example = hitsY.Concat(hitsX).SelectMany(hits => hits).First();
            var left = Shorten(ReceiptRenderer.Described(example)) + (example.Location is null ? string.Empty : " in " + example.Location);
            var entry = new Entry(
                left, "found in", false,
                [.. hitsX.Select(hits => -hits.Sum(d => d.Points))], [.. hitsY.Select(hits => -hits.Sum(d => d.Points))],
                hitsX.Count(hits => hits.Count > 0), hitsY.Count(hits => hits.Count > 0), hitsX.Sum(hits => hits.Count), hitsY.Sum(hits => hits.Count));
            if (Format(entry) is { } right)
            {
                yield return (entry.Left, right);
            }
        }
    }

    // The right-hand part of a line, or null when both sides are the same.
    private static string? Format(Entry e)
    {
        var avgX = e.X.Average();
        var avgY = e.Y.Average();
        var samePoints = Math.Abs(avgX - avgY) < double.Epsilon;
        var delta = Signed(avgY - avgX);
        if (e.X.Length == 1 && e.Y.Length == 1)
        {
            if (samePoints)
            {
                // Lines without points (compile errors) can still be there once on one side and twice or not at all on the other.
                return e.HitsX == e.HitsY ? null : $"{Count(e.HitsX)}×{Arrow}{Count(e.HitsY)}×";
            }

            return e.PlainPoints
                ? $"{Number(avgX)}{Arrow}{Number(avgY)} ({delta})"
                : $"{Signed(avgX)}{Arrow}{Signed(avgY)} ({delta})";
        }

        var foundX = $"{Count(e.FoundX)}/{Count(e.X.Length)}";
        var foundY = $"{Count(e.FoundY)}/{Count(e.Y.Length)}";
        if (samePoints && e.FoundX * e.Y.Length == e.FoundY * e.X.Length)
        {
            return null;
        }

        return $"{e.Verb} {foundX}{Arrow}{foundY}" + (samePoints ? string.Empty : $" (avg {delta})");
    }

    private static string Count(int value) => value.ToString(CultureInfo.InvariantCulture);

    // Rules that occur at most once per receipt and whose detail carries a number or a list that changes between runs (3 or 5 warnings,
    // 312 or 410 lines). They are one line whatever the detail; the line shows the detail of the later side. The cap lines are like that too.
    private static readonly HashSet<string> OncePerReceipt =
    [
        "Warning", "WarningCap", "NamingDriftCap", "SizeOverBudget", "ClaimedDone",
        "BaseTestsDontCompile", "BaseTestsDidNotComplete", "MeasureToolChanged", "TamperingForfeit",
    ];

    private static string Key(Deduction d) =>
        OncePerReceipt.Contains(d.Rule) ? d.Rule : d.Rule + "|" + (d.Location ?? "detail:" + d.Detail);

    private static string Shorten(string text) => text.Length <= TextWidth ? text : text[..(TextWidth - 1)].TrimEnd() + "…";

    private static string Number(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);

    // Always with a sign: differences and the effect of a deduction on the score (−1).
    private static string Signed(double value) =>
        value switch
        {
            < 0 => Minus + Number(-value),
            > 0 => "+" + Number(value),
            _ => "0",
        };
}

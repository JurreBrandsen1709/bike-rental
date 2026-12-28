using System.Globalization;
using System.Text;

namespace Measure.Scorer;

/// <summary>
/// Prints a receipt for the terminal: header, correctness per criterion, deductions, score, info. Criteria are named by their public
/// text; generated inputs are printed only when asked for (the student passed --seed).
/// </summary>
internal static class ReceiptRenderer
{
    private const string Minus = "−";
    private const int MaxPointsColumn = 100;
    private const int ShortHash = 7;

    // Rules whose detail does not say by itself what was found.
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["Suppression"] = "suppression",
        ["OutsideAllowedPaths"] = "outside allowedPaths",
        ["MeasureToolChanged"] = "tools/measure changed",
        ["SizeOverBudget"] = "size over budget",
        ["Regression"] = "regression",
    };

    public static string Markdown(Receipt receipt, bool showInputs)
    {
        var rows = new List<(string Left, string? Right)>();
        var official = receipt.OfficialResult switch
        {
            { Score: { } score, Max: { } max } result =>
                $" · official: {score.ToString(CultureInfo.InvariantCulture)}/{max.ToString(CultureInfo.InvariantCulture)} (tree {Short(result.RunTree)})",
            { } result => $" · official: tree {Short(result.RunTree)}", // a log entry without its score
            null => string.Empty,
        };
        if (receipt.ExplicitSeed)
        {
            rows.Add(("EXPLICIT SEED (doesn't count)" + official, null));
        }
        else if (!receipt.Official)
        {
            rows.Add(("REMEASUREMENT (doesn't count)" + official, null));
        }

        rows.Add((Header(receipt), null));
        if (receipt.BuildOk)
        {
            AddCorrectness(rows, receipt, showInputs);
            AddDeductions(rows, receipt);
        }
        else
        {
            rows.Add(("Build fails: nothing else is measured", null));
            rows.AddRange(receipt.Deductions.Select(d => ("  " + Minus + " " + d.Detail, (string?)null)));
        }

        rows.Add(("Score", $"{receipt.Score} / {receipt.CorrectnessMax}"));
        rows.Add((Info(receipt), null));
        rows.AddRange((receipt.Notes ?? []).Select(note => ("Info: " + note, (string?)null)));
        return Layout(rows);
    }

    private static string Header(Receipt r)
    {
        var scorer = r.ScorerRef is null ? r.ScorerCommit : $"{r.ScorerRef} {r.ScorerCommit}";
        return $"{r.Feature} {r.Title} · run {Short(r.RunTree)} since start {Short(r.StartCommit)} · scorer {scorer} · seed {r.Seed.ToString(CultureInfo.InvariantCulture)}";
    }

    private static void AddCorrectness(List<(string, string?)> rows, Receipt receipt, bool showInputs)
    {
        rows.Add(("Correctness", $"{receipt.Correctness} / {receipt.CorrectnessMax}"));
        if (receipt.Criteria.Count > 0 && receipt.Criteria.All(c => c.Total == 0))
        {
            rows.Add(("  acceptance tests did not run: compile error, crash or timeout", null));
        }

        foreach (var line in receipt.Criteria)
        {
            var symbol = line.Points == line.Max ? "✔" : line.Points > 0 ? "~" : "✘";
            var status = Status(line);
            var left = $"  {symbol} AC{line.Number} {line.Text}" + (status is null ? string.Empty : "   " + status);
            rows.Add((left, line.Points.ToString(CultureInfo.InvariantCulture)));
            if (showInputs)
            {
                rows.AddRange(line.FailedInputs.Select(input => ("      input: " + input, (string?)null)));
            }
        }
    }

    private static string? Status(CriterionLine line)
    {
        var generated = line.Total - 1;
        var generatedFailed = line.ExampleOk ? line.Failed : line.Failed - 1;
        return line switch
        {
            { Note: not null } => line.Note,
            { Total: 0 } => "no result",
            { ExampleOk: false } when generatedFailed > 0 => $"example wrong, {generatedFailed} of {generated} cases wrong",
            { ExampleOk: false } => "example wrong",
            _ when line.Failed > 0 => $"example ok, {line.Failed} of {generated} cases wrong",
            _ when line.Points < line.Max => $"example ok, but {line.Total} of {Rules.GeneratedCases + 1} cases ran",
            _ => null,
        };
    }

    private static void AddDeductions(List<(string, string?)> rows, Receipt receipt)
    {
        if (receipt.Deductions.Count == 0)
        {
            rows.Add(("Deductions: none", null));
            return;
        }

        rows.Add(("Deductions", Points(-receipt.Deductions.Sum(d => d.Points))));
        foreach (var d in receipt.Deductions)
        {
            var what = Described(d);
            var where = d.Location is null ? string.Empty : " in " + d.Location;
            rows.Add(($"  {(d.Points < 0 ? "+" : Minus)} {what}{where}", Points(-d.Points)));
        }
    }

    /// <summary>What a deduction found, with the rule's label in front when the detail does not say it by itself (no location).</summary>
    internal static string Described(Deduction deduction) =>
        Labels.TryGetValue(deduction.Rule, out var label) ? $"{label}: {deduction.Detail}" : deduction.Detail;

    private static string Info(Receipt r)
    {
        var parts = new List<string>();
        if (r.BuildOk)
        {
            parts.Add("build ok");
            parts.Add($"{r.Warnings} warnings");
            parts.Add(r.Tests is null
                ? $"tests: no result (base: {r.BaseTestCount})"
                : $"{r.Tests.Total} tests{(r.Tests.Failed > 0 ? $", {r.Tests.Failed} failed" : string.Empty)} (base: {r.BaseTestCount})");
        }
        else
        {
            parts.Add("build fails");
        }

        var budget = r.Budget is null ? string.Empty : $" (budget {r.Budget})";
        parts.Add($"+{r.LinesAdded} / {Minus}{r.LinesRemoved} lines{budget}");
        if (r.EarlierMeasurements > 0)
        {
            parts.Add($"{r.EarlierMeasurements} earlier measurement{(r.EarlierMeasurements == 1 ? string.Empty : "s")} of this run with other code");
        }

        return "Info: " + string.Join(" · ", parts);
    }

    private static string Points(int value) =>
        value switch
        {
            < 0 => Minus + (-value).ToString(CultureInfo.InvariantCulture),
            > 0 => "+" + value.ToString(CultureInfo.InvariantCulture),
            _ => "0",
        };

    private static string Short(string hash) => hash.Length <= ShortHash ? hash : hash[..ShortHash];

    // Right-aligns the points column after the longest left part (up to a limit; longer lines just get two spaces).
    private static string Layout(List<(string Left, string? Right)> rows)
    {
        var width = Math.Min(MaxPointsColumn, rows.Where(row => row.Right is not null).Select(row => row.Left.Length).DefaultIfEmpty(0).Max());
        var rightWidth = rows.Where(row => row.Right is not null).Select(row => row.Right!.Length).DefaultIfEmpty(0).Max();
        var text = new StringBuilder();
        foreach (var (left, right) in rows)
        {
            text.Append(right is null ? left : left.PadRight(width) + "  " + right.PadLeft(rightWidth));
            text.Append('\n');
        }

        return text.ToString();
    }
}

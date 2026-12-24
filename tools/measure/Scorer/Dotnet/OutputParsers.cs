using System.Text.RegularExpressions;

namespace Measure.Scorer;

/// <summary>What a test run reported. <paramref name="FailedTests"/> are the names as printed, without the duration.</summary>
internal sealed record TestSummary(int Passed, int Failed, int Total, IReadOnlyList<string> FailedTests);

/// <summary>Reads the text that <c>dotnet build</c> and <c>dotnet test</c> print. Anything it cannot recognise comes back as null or empty.</summary>
internal static partial class OutputParsers
{
    /// <summary>The last "N Warning(s)" line of the build, or null when the build printed none.</summary>
    internal static int? Warnings(string buildLog)
    {
        var matches = WarningCount().Matches(buildLog);
        return matches.Count == 0 ? null : int.Parse(matches[^1].Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Each distinct error line (MSBuild prints every error twice), without the trailing "[project.csproj]".</summary>
    internal static IReadOnlyList<string> CompileErrors(string buildLog) =>
        [.. Lines(buildLog)
            .Where(line => ErrorLine().IsMatch(line))
            .Select(line => ProjectSuffix().Replace(line, string.Empty).Trim())
            .Distinct()];

    /// <summary>
    /// Totals over all test assemblies of a run, or null when no summary was printed (for example when nothing was built).
    /// Understands the block that <c>dotnet test</c> prints ("Total tests: n", "Passed: n", "Failed: n") and the one-line form
    /// ("Failed: n, Passed: n, Skipped: n, Total: n").
    /// </summary>
    internal static TestSummary? TestSummary(string testLog)
    {
        int passed = 0, failed = 0, total = 0;
        var found = false;
        foreach (var line in Lines(testLog))
        {
            if (SummaryLine().Match(line) is { Success: true } oneLine)
            {
                found = true;
                failed += Number(oneLine, "failed");
                passed += Number(oneLine, "passed");
                total += Number(oneLine, "total");
            }
            else if (TotalTests().Match(line) is { Success: true } totalLine)
            {
                found = true;
                total += Number(totalLine, "n");
            }
            else if (PassedCount().Match(line) is { Success: true } passedLine)
            {
                passed += Number(passedLine, "n");
            }
            else if (FailedCount().Match(line) is { Success: true } failedLine)
            {
                failed += Number(failedLine, "n");
            }
        }

        if (!found)
        {
            return null;
        }

        var failedTests = Lines(testLog)
            .Select(line => FailedTestLine().Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups["name"].Value)
            .ToList();
        return new TestSummary(passed, failed, total, failedTests);
    }

    private static int Number(Match match, string group) =>
        int.Parse(match.Groups[group].Value, System.Globalization.CultureInfo.InvariantCulture);

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n').Select(line => line.TrimEnd('\r'));

    [GeneratedRegex(@"^[ \t]*(\d+) Warning\(s\)", RegexOptions.Multiline)]
    private static partial Regex WarningCount();

    [GeneratedRegex(@": error [A-Za-z]+\d+: ")]
    private static partial Regex ErrorLine();

    [GeneratedRegex(@"\s*\[[^\[\]]*\.\w*proj\]\s*$")]
    private static partial Regex ProjectSuffix();

    [GeneratedRegex(@"Failed:\s*(?<failed>\d+),\s*Passed:\s*(?<passed>\d+),\s*Skipped:\s*\d+,\s*Total:\s*(?<total>\d+)")]
    private static partial Regex SummaryLine();

    [GeneratedRegex(@"^Total tests:\s*(?<n>\d+)\s*$")]
    private static partial Regex TotalTests();

    [GeneratedRegex(@"^\s+Passed:\s*(?<n>\d+)\s*$")]
    private static partial Regex PassedCount();

    [GeneratedRegex(@"^\s+Failed:\s*(?<n>\d+)\s*$")]
    private static partial Regex FailedCount();

    // Two spaces, "Failed", the test name and optionally " [12 ms]". Error messages are indented deeper, so they do not match.
    [GeneratedRegex(@"^ {2}Failed (?<name>\S.*?)(?: \[[^\[\]]*\])?\s*$")]
    private static partial Regex FailedTestLine();
}

using System.Text.RegularExpressions;

namespace Measure.Scorer;

/// <summary>One line a run added: file (repo relative, forward slashes), 1-based line number in the new file, and the text without line ending.</summary>
internal sealed record AddedLine(string Path, int Line, string Text);

internal static partial class DiffParser
{
    [GeneratedRegex(@"^@@ -\d+(?:,(?<oldCount>\d+))? \+(?<newStart>\d+)(?:,(?<newCount>\d+))? @@")]
    private static partial Regex HunkHeader();

    /// <summary>Reads the added lines of a unified diff, with the file and line number they have in the new version.</summary>
    internal static IReadOnlyList<AddedLine> AddedLines(string unifiedDiff)
    {
        var result = new List<AddedLine>();
        string? path = null;
        var oldRemaining = 0;
        var newRemaining = 0;
        var newLine = 0;

        foreach (var raw in unifiedDiff.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var inHunk = oldRemaining > 0 || newRemaining > 0;

            if (!inHunk && line.StartsWith("+++ ", StringComparison.Ordinal))
            {
                path = ParsePath(line[4..]);
                continue;
            }

            if (!inHunk)
            {
                var match = HunkHeader().Match(line);
                if (match.Success)
                {
                    oldRemaining = CountOrOne(match.Groups["oldCount"]);
                    newRemaining = CountOrOne(match.Groups["newCount"]);
                    newLine = int.Parse(match.Groups["newStart"].Value, System.Globalization.CultureInfo.InvariantCulture);
                }

                continue;
            }

            switch (line.Length > 0 ? line[0] : ' ')
            {
                case '+':
                    if (path is not null)
                    {
                        result.Add(new AddedLine(path, newLine, line[1..]));
                    }

                    newLine++;
                    newRemaining--;
                    break;
                case '-':
                    oldRemaining--;
                    break;
                case '\\':
                    break; // "\ No newline at end of file"
                default:
                    newLine++;
                    newRemaining--;
                    oldRemaining--;
                    break;
            }
        }

        return result;
    }

    /// <summary>
    /// The lines added and removed in a unified diff, from its hunk headers. Every line of a diff body starts with a marker (+, -, space
    /// or \), so a line that starts with "@@" is always a hunk header.
    /// </summary>
    internal static (int Added, int Removed) LineCounts(string unifiedDiff)
    {
        var added = 0;
        var removed = 0;
        foreach (var raw in unifiedDiff.Split('\n'))
        {
            var match = HunkHeader().Match(raw);
            if (match.Success)
            {
                removed += CountOrOne(match.Groups["oldCount"]);
                added += CountOrOne(match.Groups["newCount"]);
            }
        }

        return (added, removed);
    }

    private static int CountOrOne(Group group) =>
        group.Success ? int.Parse(group.Value, System.Globalization.CultureInfo.InvariantCulture) : 1;

    // "b/src/X.cs" -> "src/X.cs"; "/dev/null" (a deleted file) -> null.
    private static string? ParsePath(string text)
    {
        var path = text.TrimEnd('\t');
        return path.StartsWith("b/", StringComparison.Ordinal) ? path[2..] : null;
    }
}

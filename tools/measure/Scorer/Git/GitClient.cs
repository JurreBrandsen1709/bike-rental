using System.Formats.Tar;

namespace Measure.Scorer;

/// <summary>
/// Git operations the scorer needs. It never changes the student's index or working folder:
/// the only thing it writes in the repo are refs under refs/measure/ and objects.
/// </summary>
internal sealed class GitClient(string repo, IProcessRunner runner)
{
    private const string ResultRefPrefix = "refs/measure/result/";

    // Make diff output independent of the student's git config (diff.noprefix, diff.mnemonicPrefix, external diff, textconv).
    private static readonly string[] StableDiffFlags = ["--src-prefix=a/", "--dst-prefix=b/", "--no-ext-diff", "--no-textconv"];

    // A diff of the run reads git attributes from the start, not from the working folder: a .gitattributes the run adds could mark its
    // files as binary (-diff) and hide their lines from the checks. The line diff also passes --text, so neither .git/info/attributes
    // nor a NUL byte in a file hides its lines (the size count leaves real binary files out, as before). GIT_ATTR_SOURCE needs git 2.40
    // or later; older versions ignore it and the line diff still gets --text.
    private static Dictionary<string, string> AttributesOf(string commit) => new() { ["GIT_ATTR_SOURCE"] = commit };

    internal static string StartRef(string feature) => "refs/measure/start/" + feature;

    /// <summary>
    /// Records the commit a feature starts from. Without <paramref name="at"/> the working folder must be clean,
    /// otherwise the start would not describe what the student begins with.
    /// </summary>
    internal string RecordStart(string feature, string? at)
    {
        if (at is null && Git(["status", "--porcelain"], optionalLocks: false).Trim().Length > 0)
        {
            throw new ScorerException("Commit or stash your changes before start.");
        }

        var commit = ResolveCommit(at ?? "HEAD");
        Git(["update-ref", StartRef(feature), commit]);
        Git(["update-ref", "-d", ResultRefPrefix + feature]);
        return commit;
    }

    /// <summary>The full hash of the commit <paramref name="rev"/> names.</summary>
    internal string ResolveCommit(string rev) => Git(["rev-parse", "--verify", rev + "^{commit}"]).Trim();

    /// <summary>
    /// Stores <paramref name="content"/> as a git object and points refs/measure/result/&lt;feature&gt; at it, so the official result
    /// lives next to the start ref and survives a deleted log. Written from a temp file because the process runner has no stdin.
    /// </summary>
    internal void WriteResult(string feature, string content)
    {
        var file = Path.Combine(Path.GetTempPath(), "measure-result-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file, content);
            var blob = Git(["hash-object", "-w", "--no-filters", "--", file]).Trim();
            Git(["update-ref", ResultRefPrefix + feature, blob]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>The content stored by <see cref="WriteResult"/>, or null when this feature has no result since its start.</summary>
    internal string? ReadResult(string feature)
    {
        var result = Run(["cat-file", "blob", ResultRefPrefix + feature]);
        return result.ExitCode == 0 ? result.StdOut : null;
    }

    internal string? ReadStart(string feature)
    {
        var result = Run(["rev-parse", "--verify", "--quiet", StartRef(feature) + "^{commit}"]);
        return result.ExitCode == 0 ? result.StdOut.Trim() : null;
    }

    /// <summary>
    /// Tree of the working folder (tracked, modified and untracked files, respecting .gitignore),
    /// built in a copy of the index so the student's real index stays as it was.
    /// </summary>
    internal string SnapshotTree()
    {
        var indexPath = Path.GetFullPath(Git(["rev-parse", "--git-path", "index"]).Trim(), repo);
        var copy = Path.Combine(Path.GetTempPath(), "measure-index-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (File.Exists(indexPath))
            {
                File.Copy(indexPath, copy);
            }

            var env = new Dictionary<string, string> { ["GIT_INDEX_FILE"] = copy };
            Git(["add", "-A", "."], env);
            return Git(["write-tree"], env).Trim();
        }
        finally
        {
            File.Delete(copy);
        }
    }

    /// <summary>
    /// Writes the files of <paramref name="treeish"/> into <paramref name="targetDir"/> (created when missing); with
    /// <paramref name="paths"/>, only the files under those paths, each of which must exist in the tree.
    /// </summary>
    internal void Materialize(string treeish, string targetDir, params string[] paths)
    {
        Directory.CreateDirectory(targetDir);
        var archive = Path.Combine(Path.GetTempPath(), "measure-archive-" + Guid.NewGuid().ToString("N") + ".tar");
        try
        {
            // --output keeps the binary tar out of the text-based process runner.
            Git(["archive", "--format=tar", "--output", archive, treeish, .. paths.Length == 0 ? [] : (string[])["--", .. paths]]);
            TarFile.ExtractToDirectory(archive, targetDir, overwriteFiles: true);
        }
        finally
        {
            File.Delete(archive);
        }
    }

    internal string Diff(string from, string to, params string[] paths) =>
        Git(["diff", "-U0", "--no-color", "--no-renames", "--text", .. StableDiffFlags, from, to, "--", .. paths], AttributesOf(from));

    internal IReadOnlyList<(char Status, string Path)> ChangedFiles(string from, string to) =>
        [.. Lines(Git(["diff", "--name-status", "--no-renames", .. StableDiffFlags, from, to]))
            .Select(ParseNameStatus)];

    internal (int Added, int Removed) NumStat(string from, string to, params string[] paths)
    {
        var added = 0;
        var removed = 0;
        foreach (var line in Lines(Git(["diff", "--numstat", "--no-renames", .. StableDiffFlags, from, to, "--", .. paths], AttributesOf(from))))
        {
            var parts = line.Split('\t');
            if (parts.Length < 3)
            {
                throw new ScorerException($"Unexpected line in git diff --numstat output: '{line}'.");
            }

            // Binary files show "-" for both counts and count as nothing.
            added += int.TryParse(parts[0], out var a) ? a : 0;
            removed += int.TryParse(parts[1], out var r) ? r : 0;
        }

        return (added, removed);
    }

    internal IReadOnlyList<string> ListFiles(string treeish, string path) =>
        [.. Lines(Git(["ls-tree", "-r", "--name-only", treeish, "--", path]))];

    /// <summary>Text of <paramref name="path"/> as committed in <paramref name="rev"/> (git show rev:path).</summary>
    internal string Show(string rev, string path) => Git(["show", rev + ":" + path]);

    internal string ShortHash(string rev) => Git(["rev-parse", "--short", rev]).Trim();

    private static (char Status, string Path) ParseNameStatus(string line)
    {
        var parts = line.Split('\t', 2);
        return parts.Length == 2 && parts[0].Length == 1
            ? (parts[0][0], parts[1])
            : throw new ScorerException($"Unexpected line in git diff --name-status output: '{line}'.");
    }

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0);

    private ProcessResult Run(IReadOnlyList<string> args, IReadOnlyDictionary<string, string>? env = null, bool optionalLocks = true)
    {
        // quotepath off keeps non-ASCII file names readable in diff and ls-tree output.
        string[] prefix = ["-c", "core.quotepath=off"];
        if (!optionalLocks)
        {
            // status refreshes the index by default; the scorer must leave the real index alone.
            env = new Dictionary<string, string>(env ?? new Dictionary<string, string>()) { ["GIT_OPTIONAL_LOCKS"] = "0" };
        }

        return runner.Run("git", [.. prefix, .. args], repo, env);
    }

    private string Git(IReadOnlyList<string> args, IReadOnlyDictionary<string, string>? env = null, bool optionalLocks = true)
    {
        var result = Run(args, env, optionalLocks);
        return result.ExitCode == 0
            ? result.StdOut
            : throw new ScorerException($"git {string.Join(' ', args)} failed (exit code {result.ExitCode}):{Environment.NewLine}{result.Output.TrimEnd()}");
    }
}

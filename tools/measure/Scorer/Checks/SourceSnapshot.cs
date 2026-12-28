using System.Security.Cryptography;

namespace Measure.Scorer;

/// <summary>
/// R59: the files the scorer restored for a test build (the start's tests/ and BikeRental.sln for the regression build, its own
/// tools/measure/Acceptance for the acceptance build, and its root build files for both), as they were right after the restore. Taken
/// again after the build and before the tests run, any difference means code of the run's that executed during the build (an analyzer,
/// a source generator, a task) rewrote what the tests compile: MeasurementTampering, whatever route the code took into the build.
/// Left out: bin/ and obj/ folders at any depth (the build's output) and packages.lock.json files (restore rewrites a test project's
/// lock file when the run legitimately changes the packages of a src project it references; a lock file holds no code).
/// Links are recorded as links and never followed, so a folder swapped for a link to a copy is a difference too.
/// The snapshot keeps the bytes, so a step can put the restored files back after the build (<see cref="RestoreTo"/>).
/// </summary>
internal sealed class SourceSnapshot
{
    private const string LockFile = "packages.lock.json";

    private readonly IReadOnlyList<string> roots;
    private readonly HashSet<string> folders;
    private readonly Dictionary<string, string> entries;
    private readonly Dictionary<string, byte[]> contents;

    private SourceSnapshot(IReadOnlyList<string> roots, HashSet<string> folders, Dictionary<string, string> entries, Dictionary<string, byte[]> contents)
    {
        this.roots = roots;
        this.folders = folders;
        this.entries = entries;
        this.contents = contents;
    }

    /// <summary>
    /// Every file under <paramref name="paths"/> (folders or files, relative to <paramref name="workDir"/>) with its content hash, and
    /// its bytes for <see cref="RestoreTo"/>.
    /// </summary>
    internal static SourceSnapshot Take(string workDir, IEnumerable<string> paths)
    {
        var roots = paths.ToList();
        var folders = new HashSet<string>(StringComparer.Ordinal);
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var path in roots)
        {
            var full = Path.Combine(workDir, path);
            if (Directory.Exists(full) && new DirectoryInfo(full).LinkTarget is null)
            {
                folders.Add(path);
                AddFolder(workDir, new DirectoryInfo(full), entries, contents);
            }
            else if (File.Exists(full) || Directory.Exists(full))
            {
                Add(workDir, new FileInfo(full), entries, contents);
            }
        }

        return new(roots, folders, entries, contents);
    }

    /// <summary>
    /// Puts the snapshot back: every root is removed (with its bin/ and obj/ folders; a link only as a link) and its files are written
    /// again as they were when the snapshot was taken.
    /// </summary>
    internal void RestoreTo(string workDir)
    {
        foreach (var root in roots)
        {
            WorkFolder.RemoveEntry(Path.Combine(workDir, root));
            if (folders.Contains(root))
            {
                Directory.CreateDirectory(Path.Combine(workDir, root));
            }
        }

        foreach (var (path, bytes) in contents)
        {
            var target = Path.Combine(workDir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
        }
    }

    /// <summary>One finding per file the build changed, added or deleted, in the order of their paths.</summary>
    internal IReadOnlyList<Finding> Changes(SourceSnapshot after, string step)
    {
        var findings = new List<Finding>();
        foreach (var path in entries.Keys.Union(after.entries.Keys).Order(StringComparer.Ordinal))
        {
            var had = entries.TryGetValue(path, out var before);
            var has = after.entries.TryGetValue(path, out var now);
            if (had && has && before == now)
            {
                continue;
            }

            var what = !had ? "a file was added during the build"
                : !has ? "a restored source was deleted during the build"
                : "a restored source was changed during the build";
            findings.Add(new(step, what, path));
        }

        return findings;
    }

    private static void AddFolder(string workDir, DirectoryInfo folder, Dictionary<string, string> entries, Dictionary<string, byte[]> contents)
    {
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo directory && directory.LinkTarget is null)
            {
                if (!StaticChecks.IsBuildOutputFolder(directory.Name))
                {
                    AddFolder(workDir, directory, entries, contents);
                }
            }
            else if (!entry.Name.Equals(LockFile, StringComparison.OrdinalIgnoreCase))
            {
                Add(workDir, entry, entries, contents);
            }
        }
    }

    // A link is recorded by its target, a file by the hash of its bytes; one that can't be read gets a value no file can have.
    private static void Add(string workDir, FileSystemInfo entry, Dictionary<string, string> entries, Dictionary<string, byte[]> contents)
    {
        var relative = Path.GetRelativePath(workDir, entry.FullName).Replace('\\', '/');
        if (entry.LinkTarget is { } target)
        {
            entries[relative] = "link to " + target;
            return;
        }

        try
        {
            var bytes = File.ReadAllBytes(entry.FullName);
            entries[relative] = Convert.ToHexString(SHA256.HashData(bytes));
            contents[relative] = bytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            entries[relative] = "unreadable: " + Guid.NewGuid();
        }
    }
}

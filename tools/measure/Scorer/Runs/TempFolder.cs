namespace Measure.Scorer;

/// <summary>
/// A new folder under the system temp folder, deleted on dispose. Its path has every symbolic link resolved: on macOS the temp folder
/// lives under /var, a link to /private/var, and MSBuild then drops the Acceptance project's ProjectReference to the run's src/.
/// </summary>
internal sealed class TempFolder : IDisposable
{
    private TempFolder(string path) => Path = path;

    public string Path { get; }

    public static TempFolder Create()
    {
        var path = RealPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "measure-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(path);
        return new TempFolder(path);
    }

    /// <summary>
    /// <paramref name="path"/> made absolute with each existing folder that is a symbolic link replaced by its final target.
    /// Parts that do not exist yet are kept as they are.
    /// </summary>
    public static string RealPath(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        var root = System.IO.Path.GetPathRoot(full) ?? string.Empty;
        var current = root;
        var parts = full[root.Length..].Split(
            [System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            current = System.IO.Path.Combine(current, part);
            var info = new DirectoryInfo(current);
            if (info.Exists && info.LinkTarget is not null)
            {
                // A relative link target is resolved against the folder that holds the link; the result can be a link again.
                current = RealPath(info.ResolveLinkTarget(returnFinalTarget: true)!.FullName);
            }
        }

        return current;
    }

    public void Dispose() => TryDelete(out _);

    /// <summary>Deletes the folder. A file the system will not let go of (a process still holds it) is reported, not thrown.</summary>
    public bool TryDelete(out string? problem)
    {
        problem = null;
        try
        {
            if (Directory.Exists(Path))
            {
                // Git and NuGet can leave read-only files, which block deletion on Windows.
                foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(Path, recursive: true);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = ex.Message;
            return false;
        }
    }
}

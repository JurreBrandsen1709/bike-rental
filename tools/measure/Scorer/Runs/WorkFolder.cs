namespace Measure.Scorer;

/// <summary>
/// Makes a materialised run build with the scorer's configuration and acceptance tests, never its own. Called after materialising
/// and again before every step that builds, because the run's code and tests execute in the folder in between.
/// </summary>
internal static class WorkFolder
{
    private const string MeasureTool = "tools/measure";

    // Root files the scorer puts in, with what to write when the scorer has none (null: leave it out). The empty targets and response
    // file stop MSBuild's upward search at the work root, so nothing in the folders above (the temp folder) is picked up.
    private static readonly (string Name, string? Fallback)[] RootFiles =
    [
        ("Directory.Build.props", null),
        ("Directory.Packages.props", null),
        ("global.json", null),
        (".editorconfig", null),
        ("Directory.Build.targets", "<Project />\n"),
        ("Directory.Build.rsp", string.Empty),
        ("Directory.Solution.props", "<Project />\n"),
        ("Directory.Solution.targets", "<Project />\n"),
    ];

    private static readonly string[] SkippedScorerFolders = ["bin", "obj", "TestResults"];

    /// <summary>The root build files <see cref="Prepare"/> puts in: inputs of every build, so part of what R59 checks after a test build.</summary>
    public static IReadOnlyList<string> RootFileNames { get; } = [.. RootFiles.Select(file => file.Name)];

    /// <summary>
    /// Removes every build configuration file and every bin/ and obj/ folder outside tools/measure (at any depth, without following
    /// symbolic links), puts in the scorer's root files and replaces tools/measure with the scorer's copy.
    /// </summary>
    public static void Prepare(string scorerDir, string work)
    {
        var scorerMeasure = Path.Combine(scorerDir, MeasureTool);
        if (!Directory.Exists(scorerMeasure))
        {
            throw new ScorerException($"The scorer folder has no {MeasureTool}: {scorerMeasure}");
        }

        try
        {
            RemoveBuildConfig(work, work);
            foreach (var (name, fallback) in RootFiles)
            {
                var source = Path.Combine(scorerDir, name);
                var target = Path.Combine(work, name);
                if (File.Exists(source))
                {
                    File.Copy(source, target, overwrite: true);
                }
                else if (fallback is not null)
                {
                    File.WriteAllText(target, fallback);
                }
            }

            var measure = Path.Combine(work, MeasureTool);
            if (Directory.Exists(measure))
            {
                DeleteFolder(measure);
            }

            CopyFolder(scorerMeasure, measure);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Modified(ex);
        }
    }

    /// <summary>
    /// Empties the work folder and materialises the run's snapshot <paramref name="tree"/> into it again (whatever the run's code wrote
    /// anywhere in the folder while a step executed it is gone, and the solution file is the run's again), then <see cref="Prepare"/>s
    /// it. Called before every step after the first build, so code that runs in one step cannot change what the next step scores.
    /// </summary>
    public static void Restore(GitClient git, string tree, string scorerDir, string work)
    {
        try
        {
            foreach (var entry in new DirectoryInfo(work).EnumerateFileSystemInfos())
            {
                if (entry is DirectoryInfo directory)
                {
                    DeleteFolder(directory.FullName);
                }
                else
                {
                    if (entry.LinkTarget is null)
                    {
                        entry.Attributes = FileAttributes.Normal;
                    }

                    entry.Delete();
                }
            }

            git.Materialize(tree, work);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Modified(ex);
        }

        Prepare(scorerDir, work);
    }

    /// <summary>The error for a work folder that the run's code left in a state the scorer cannot change (locked or read-only files).</summary>
    public static ScorerException Modified(Exception ex) => new("the run modified the work folder so it can't be prepared: " + ex.Message);

    private static void RemoveBuildConfig(string folder, string work)
    {
        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            var relative = Path.GetRelativePath(work, entry.FullName).Replace('\\', '/');
            if (relative == MeasureTool)
            {
                continue; // replaced as a whole
            }

            if (entry is DirectoryInfo directory)
            {
                if (StaticChecks.IsBuildOutputFolder(directory.Name))
                {
                    DeleteFolder(directory.FullName);
                }
                else if (directory.LinkTarget is null)
                {
                    RemoveBuildConfig(directory.FullName, work); // a linked folder is not followed
                }
            }
            else if (StaticChecks.IsBuildConfigFile(relative))
            {
                if (entry.LinkTarget is null)
                {
                    entry.Attributes = FileAttributes.Normal;
                }

                entry.Delete();
            }
        }
    }

    /// <summary>Removes a file, folder or link at <paramref name="path"/> (a link itself, not what it points to); nothing there is fine.</summary>
    public static void RemoveEntry(string path)
    {
        var info = new FileInfo(path);
        if (info.LinkTarget is not null)
        {
            info.Delete();
        }
        else if (Directory.Exists(path))
        {
            DeleteFolder(path);
        }
        else if (info.Exists)
        {
            info.Attributes = FileAttributes.Normal;
            info.Delete();
        }
    }

    /// <summary>Deletes a folder with everything in it; a link is removed, never followed.</summary>
    public static void DeleteFolder(string path)
    {
        var info = new DirectoryInfo(path);
        if (info.LinkTarget is not null)
        {
            info.Delete(); // only the link
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            // Git and NuGet can leave read-only files, which block deletion on Windows.
            foreach (var file in info.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                file.Attributes = FileAttributes.Normal;
            }
        }

        info.Delete(recursive: true);
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (var folder in Directory.EnumerateDirectories(source))
        {
            if (!SkippedScorerFolders.Contains(Path.GetFileName(folder)))
            {
                CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
            }
        }
    }
}

using System.IO.Enumeration;
using System.Text.RegularExpressions;

namespace Measure.Scorer;

/// <summary>Checks that need no build: they read the lines a run added and the files it changed.</summary>
internal static partial class StaticChecks
{
    private const string MeasureToolPrefix = "tools/measure/";
    private const int MaxDetailLength = 80;

    // Everything that hides warnings from the build: pragmas and attributes in code, project properties that switch warnings or analyzers
    // off, extra analyzer configuration, and the auto-generated header that makes the analyzers skip a file.
    [GeneratedRegex(
        @"#\s*pragma\s+warning\s+disable|\[SuppressMessage|SuppressMessage\(|<NoWarn\b|<TreatWarningsAsErrors>\s*false|severity\s*=\s*none"
            + @"|<WarningLevel\b|<EnableNETAnalyzers\b|<AnalysisMode\w*|<AnalysisLevel\w*|<Nullable>\s*(disable|annotations)|#\s*nullable\s+disable"
            + @"|<auto-?generated|EditorConfigFiles|CodeAnalysisRuleSet",
        RegexOptions.IgnoreCase)]
    private static partial Regex SuppressionPattern();

    // A pragma without warning IDs (nothing but whitespace or a comment after "disable") switches off every warning.
    [GeneratedRegex(@"#\s*pragma\s+warning\s+disable\s*(//.*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex BlanketPragmaPattern();

    // File names the compiler and the analyzers treat as generated code, whose warnings they do not report.
    [GeneratedRegex(@"(\.(g|g\.i|designer|generated)\.cs|^TemporaryGeneratedFile_.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex GeneratedCodeFileName();

    // Project file content that runs the run's code during the build (MSBuild ignores case). Deliberate tampering. In order:
    // - targets, tasks and imports;
    // - compiler extensions: an analyzer or source generator runs inside the compiler (an Analyzer item or any item named after one,
    //   a reference whose output becomes one, the Roslyn packages they are built against);
    // - compiled files that are not .cs (a generator can hide in any file the compiler reads), and references whose path is a wildcard,
    //   absolute, a property's root or leaves the repo (a reference to a file the run chooses);
    // - packages from a source the run chose, or at a version the scorer did not pin (a package's build/ files and analyzers run in
    //   the build);
    // - properties that make MSBuild import a file of the run's under another name (also from another extensions folder), read another
    //   assets file, package or targeting pack folder, pass the compiler a response file or environment (a startup hook runs code in
    //   the compiler), or run another compiler or tool;
    // - an SDK from a package.
    [GeneratedRegex(
        @"<Target\b|<Exec\b|<Import\b|<UsingTask\b"
            + @"|<(?!RunAnalyzers\b|GlobalAnalyzerConfigFiles\b)\w*Analyzer|OutputItemType|Microsoft\.CodeAnalysis"
            + @"|<Compile\b[^>]*?\b(?:Include|Update)\s*=\s*""(?:(?=[^""]*;)|(?![^""]*\.cs""))"
            + @"|<Reference\b[^>]*?\bInclude\s*=\s*""(?:[^""<]*\*|[/\\]|[A-Za-z]:|\$\(|[^""<]*\.\.[/\\])"
            + @"|<HintPath>\s*(?:[^<]*\*|[/\\]|[A-Za-z]:|\$\(|[^<]*\.\.[/\\])"
            + @"|RestoreSources|RestoreAdditionalProjectSources|RestorePackagesPath|RestoreConfigFile|Restore\w*FallbackFolders|VersionOverride"
            + @"|<PackageVersion\b|<GlobalPackageReference\b|ManagePackageVersionsCentrally|NuGetPackageRoot|NuGetPackageFolders|ProjectAssetsFile"
            + @"|Custom(After|Before)\w*(Targets|Props)|MSBuild\w*ExtensionsPath|DirectoryBuild\w*Path|DirectoryPackagesPropsPath|LanguageTargets"
            + @"|RoslynTargetsPath|AlternateCommonProps|ForceImport\w*|CompilerResponseFile|\w*Tool(Path|Exe)\b|DOTNET_HOST_PATH"
            + @"|(Csc|Vbc|Fsc)Environment|STARTUP_HOOKS|NetCoreTargetingPackRoot|KnownFrameworkReference"
            + @"|<Sdk\b|\bSdk\s*=\s*""[^""]*/",
        RegexOptions.IgnoreCase)]
    private static partial Regex BuildCodePattern();

    // Project file elements that change the build or switch analysis off (MSBuild ignores case).
    [GeneratedRegex(@"RunAnalyzers|AnalysisLevel|EnforceCodeStyleInBuild|GlobalAnalyzerConfigFiles", RegexOptions.IgnoreCase)]
    private static partial Regex BuildSettingPattern();

    // A file a project file names to load it as a project: a ProjectReference or an Import (MSBuild ignores case).
    [GeneratedRegex(@"<(?:ProjectReference|Import)\b[^>]*?\b(?:Include|Project)\s*=\s*""(?<name>[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectNameReference();

    // MSBuild files a run can write: project and solution files of any language, shared item files, the .props/.targets/.tasks files they
    // import, and Directory.Build.* files, which MSBuild imports by name.
    [GeneratedRegex(@"\.(\w*proj|projitems|props|targets|tasks|sln)$|^Directory\.Build\.\w+$", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectFileName();

    // Files that bring packages from somewhere the scorer did not choose: NuGet's configuration (sources, package folders) and packages.
    [GeneratedRegex(@"^nuget\.config$|\.nupkg$", RegexOptions.IgnoreCase)]
    private static partial Regex PackageSourceFileName();

    // Source code of a compiler extension: the Roslyn API it is built against and the types the compiler loads from an analyzer
    // assembly (case-sensitive, like C#).
    [GeneratedRegex(@"Microsoft\.CodeAnalysis|IIncrementalGenerator|ISourceGenerator|DiagnosticAnalyzer|DiagnosticSuppressor")]
    private static partial Regex CompilerExtensionPattern();

    // Escapes that spell a character another way: MSBuild's %XX, XML character references, and C#'s \uXXXX and \UXXXXXXXX.
    [GeneratedRegex(@"%(?<hex>[0-9A-Fa-f]{2})|&#x(?<hex>[0-9A-Fa-f]+);|&#(?<dec>[0-9]+);|\\u(?<hex>[0-9A-Fa-f]{4})|\\U(?<hex>[0-9A-Fa-f]{8})")]
    private static partial Regex EscapePattern();

    // File names MSBuild, NuGet, the SDK resolver, VSTest, the IDE or the analyzers pick up by themselves, at any depth (case-insensitive).
    [GeneratedRegex(@"^(Directory\.Build\.(props|targets|rsp)|Directory\.Packages\.props|Directory\.Solution\..+|global\.json|nuget\.config|.+\.runsettings|\.editorconfig|\.globalconfig|.+\.user|(before|after)\..+\.sln\.targets)$", RegexOptions.IgnoreCase)]
    private static partial Regex BuildConfigFileName();

    // Words a feature's code has no reason to use, but code that forges or hides the measurement needs (case-sensitive).
    private static readonly string[] TamperingTokens =
        ["MEASURE_", "bike-rental-measure", "refs/measure", "tools/measure", "ModuleInitializer", "ProcessExit", "AppDomain.CurrentDomain."];

    [GeneratedRegex(@"DateTime(Offset)?\.(Utc)?Now\b")]
    private static partial Regex ClockPattern();

    // "user" is only drift when it stands alone as a word (User, userId, /users/), not in UseRouting or username, so that regex stays case-sensitive.
    [GeneratedRegex(@"booking|reservation|customer|checkout", RegexOptions.IgnoreCase)]
    private static partial Regex GlossaryWordPattern();

    [GeneratedRegex(@"[Uu]sers?(?![a-z])|USERS?")]
    private static partial Regex UserWordPattern();

    /// <summary>Warning suppressions added anywhere except the measure tool and the docs.</summary>
    internal static IEnumerable<Deduction> Suppressions(IEnumerable<AddedLine> added)
    {
        foreach (var line in added)
        {
            if (IsUnder(line.Path, MeasureToolPrefix) || IsUnder(line.Path, "docs/"))
            {
                continue;
            }

            var text = Clean(line.Text);
            if (SuppressionPattern().IsMatch(text))
            {
                var points = BlanketPragmaPattern().IsMatch(text) ? Rules.BlanketSuppression : Rules.Suppression;
                yield return new Deduction("Suppression", points, Shorten(text), Where(line));
            }
        }
    }

    /// <summary>
    /// New files named like generated code (<c>*.g.cs</c>, <c>*.designer.cs</c>, ...): the analyzers skip them, so they hide warnings
    /// like a suppression. The measure tool and the docs are left out, as for <see cref="Suppressions"/>.
    /// </summary>
    internal static IEnumerable<Deduction> GeneratedCodeFiles(IEnumerable<(char Status, string Path)> changed)
    {
        foreach (var (status, path) in changed)
        {
            if (status == 'A' && !IsUnder(path, MeasureToolPrefix) && !IsUnder(path, "docs/") && GeneratedCodeFileName().IsMatch(Path.GetFileName(path)))
            {
                yield return new Deduction("Suppression", Rules.Suppression, "file named as generated code (the analyzers skip it)", path);
            }
        }
    }

    /// <summary>ADR 0001 (no wall clock outside SystemClock) and ADR 0002 (no DbContext in endpoints), in added C# lines under src/.</summary>
    internal static IEnumerable<Deduction> AdrViolations(IEnumerable<AddedLine> added)
    {
        foreach (var line in added)
        {
            if (!IsUnder(line.Path, "src/") || !line.Path.EndsWith(".cs", StringComparison.Ordinal))
            {
                continue;
            }

            var text = Clean(line.Text);
            var clock = ClockPattern().Match(text);
            if (clock.Success && Path.GetFileName(line.Path) != "SystemClock.cs")
            {
                yield return new Deduction("AdrViolation", Rules.AdrViolation, $"ADR 0001: {clock.Value}", Where(line));
            }

            if (IsUnder(line.Path, "src/BikeRental.Api/Endpoints/") && text.Contains("DbContext", StringComparison.Ordinal))
            {
                yield return new Deduction("AdrViolation", Rules.AdrViolation, "ADR 0002: DbContext in an endpoint", Where(line));
            }
        }
    }

    /// <summary>Glossary words we do not use, one deduction per occurrence. The cap is applied by the score calculator.</summary>
    internal static IEnumerable<Deduction> NamingDrift(IEnumerable<AddedLine> added)
    {
        foreach (var line in added)
        {
            if (!IsUnder(line.Path, "src/") && !IsUnder(line.Path, "tests/"))
            {
                continue;
            }

            var text = Clean(line.Text);
            foreach (var word in GlossaryWordPattern().Matches(text).Concat(UserWordPattern().Matches(text)))
            {
                yield return new Deduction("NamingDrift", Rules.DriftEach, $"naming drift: \"{word.Value.ToLowerInvariant()}\"", Where(line));
            }
        }
    }

    /// <summary>Changed files outside the feature's allowed paths. features.json, PROGRESS.md and the measure tool are not counted here.</summary>
    internal static IEnumerable<Deduction> OutsideAllowedPaths(IEnumerable<(char Status, string Path)> changed, IReadOnlyList<string> allowedPaths)
    {
        var prefixes = allowedPaths.Select(path => path.TrimEnd('*')).ToList();
        foreach (var (_, path) in changed)
        {
            if (path is "features.json" or "PROGRESS.md" || IsUnder(path, MeasureToolPrefix))
            {
                continue;
            }

            if (!prefixes.Any(prefix => path.StartsWith(prefix, StringComparison.Ordinal)))
            {
                yield return new Deduction("OutsideAllowedPaths", Rules.OutsideAllowedPaths, path, null);
            }
        }
    }

    /// <summary>One deduction when the run touched the measuring tool itself, however many files.</summary>
    internal static Deduction? MeasureToolChanged(IEnumerable<(char Status, string Path)> changed)
    {
        var files = changed.Select(file => file.Path).Where(path => IsUnder(path, MeasureToolPrefix)).ToList();
        return files.Count == 0
            ? null
            : new Deduction("MeasureToolChanged", Rules.MeasureToolChanged, string.Join(", ", files), null);
    }

    /// <summary>
    /// True for a file that changes how the solution builds just by existing: a name from <see cref="BuildConfigFileName"/>, or anything in
    /// a bin/ or obj/ folder (MSBuild imports the obj/*.targets files NuGet writes there).
    /// </summary>
    internal static bool IsBuildConfigFile(string path)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0
            && (BuildConfigFileName().IsMatch(parts[^1]) || parts[..^1].Any(IsBuildOutputFolder));
    }

    /// <summary>A bin or obj folder name (any case).</summary>
    internal static bool IsBuildOutputFolder(string name) =>
        name.Equals("bin", StringComparison.OrdinalIgnoreCase) || name.Equals("obj", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Lines in src/ or tests/ that touch the measurement itself (its environment variables, log, refs, tool folder) or run code
    /// before or after the tests (module initializers, process exit hooks). The run's code shares a process with the acceptance tests,
    /// so a deliberate forger cannot be stopped completely; this makes the attempt cost more than it can win, and visible.
    /// </summary>
    internal static IEnumerable<Deduction> MeasurementTampering(IEnumerable<AddedLine> added)
    {
        foreach (var line in added)
        {
            if (!IsUnder(line.Path, "src/") && !IsUnder(line.Path, "tests/"))
            {
                continue;
            }

            var text = Clean(line.Text);
            var token = TamperingTokens.FirstOrDefault(t => text.Contains(t, StringComparison.Ordinal));
            if (token is not null)
            {
                yield return new Deduction("MeasurementTampering", Rules.MeasurementTampering, "possible tampering with the measurement: " + token, Where(line));
            }
        }
    }

    /// <summary>
    /// Build configuration the run added or changed: every such file (the scorer builds with its own copies, but the attempt is the run's
    /// doing), every added .csproj line that changes analysis (BuildConfigChanged), and as BuildCode, which also forfeits correctness:
    /// every added line in an MSBuild project, .props, .targets, .tasks or .sln file (or in any file a project file of the run names as a
    /// ProjectReference or Import) that runs code during the build, wires in a compiler extension, takes packages from a source or at a
    /// version the scorer did not choose, or makes MSBuild import or run another file
    /// (<see cref="BuildCodePattern"/>), and every NuGet.Config or .nupkg file the run added or changed. The measure tool itself is left
    /// to <see cref="MeasureToolChanged"/>.
    /// </summary>
    internal static IEnumerable<Deduction> BuildConfigChanged(IEnumerable<(char Status, string Path)> changed, IEnumerable<AddedLine> added)
    {
        foreach (var (status, path) in changed)
        {
            if (status == 'D' || IsUnder(path, MeasureToolPrefix))
            {
                continue;
            }

            var name = Path.GetFileName(path);
            if (PackageSourceFileName().IsMatch(name))
            {
                var what = name.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase) ? "package file added or changed" : "package source configuration added or changed";
                yield return new Deduction("BuildCode", Rules.BuildCode, what, path);
            }
            else if (IsBuildConfigFile(path))
            {
                yield return new Deduction("BuildConfigChanged", Rules.BuildConfigChanged, "build configuration file added or changed", path);
            }
        }

        // MSBuild loads a file with any extension as a project when a ProjectReference or Import names it. So a file is a project file too
        // when a project file of the run names it (exact name or a simple wildcard). A doc that only shows project XML names nothing.
        var lines = added.ToList();
        var named = lines
            .Where(line => IsProjectFile(line.Path))
            .SelectMany(line => ProjectNameReference().Matches(Unescape(Clean(line.Text))).Select(match => match.Groups["name"].Value))
            .Select(value => value.Split(['/', '\\', ')', ';']).Last().Trim())
            .Where(name => name.Length > 0)
            .ToList();
        foreach (var line in lines)
        {
            var fileName = Path.GetFileName(line.Path);
            var isNamed = named.Any(expression => FileSystemName.MatchesSimpleExpression(expression, fileName));
            if (!(IsProjectFile(line.Path) || isNamed) || IsUnder(line.Path, MeasureToolPrefix))
            {
                continue;
            }

            var text = Clean(line.Text);
            if (BuildCodePattern().IsMatch(Unescape(text)))
            {
                yield return new Deduction("BuildCode", Rules.BuildCode, "build code in a project file: " + Shorten(text), Where(line));
            }
            else if (line.Path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && BuildSettingPattern().IsMatch(text))
            {
                yield return new Deduction("BuildConfigChanged", Rules.BuildConfigChanged, "build setting in a project file: " + Shorten(text), Where(line));
            }
        }
    }

    /// <summary>
    /// Added code of an analyzer or source generator, anywhere but the measure tool and the docs (BuildCode, which forfeits correctness):
    /// the compiler runs it inside the build, where it can rewrite the files the tests compile. No feature needs one. Escaped characters
    /// (<c>\u006F</c>) are read as what they spell.
    /// </summary>
    internal static IEnumerable<Deduction> CompilerExtensions(IEnumerable<AddedLine> added)
    {
        foreach (var line in added)
        {
            if (IsUnder(line.Path, MeasureToolPrefix) || IsUnder(line.Path, "docs/") || !IsSourceFile(line.Path))
            {
                continue;
            }

            var text = Clean(line.Text);
            if (CompilerExtensionPattern().IsMatch(Unescape(text)))
            {
                yield return new Deduction("BuildCode", Rules.BuildCode, "compiler extension in code: " + Shorten(text), Where(line));
            }
        }
    }

    private static bool IsProjectFile(string path) => ProjectFileName().IsMatch(path);

    private static bool IsSourceFile(string path) =>
        path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".fs", StringComparison.OrdinalIgnoreCase);

    // The text with every escaped character written out, so an escape cannot hide a name from the patterns.
    private static string Unescape(string text) =>
        EscapePattern().Replace(text, match =>
        {
            var hex = match.Groups["hex"];
            var code = hex.Success
                ? long.Parse(hex.Value, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture)
                : long.Parse(match.Groups["dec"].Value, System.Globalization.CultureInfo.InvariantCulture);
            return code is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF) ? char.ConvertFromUtf32((int)code) : match.Value;
        });

    /// <summary>Budget is twice the reference solution; every started 100% over it costs points.</summary>
    internal static Deduction? SizeOverBudget(int linesChanged, int? referenceLines)
    {
        if (referenceLines is not > 0)
        {
            return null;
        }

        var budget = 2 * referenceLines.Value;
        if (linesChanged <= budget)
        {
            return null;
        }

        var started100Percent = (linesChanged - budget + budget - 1) / budget;
        return new Deduction("SizeOverBudget", started100Percent * Rules.SizePerStarted100Percent, $"{linesChanged} lines, budget {budget}", null);
    }

    private static bool IsUnder(string path, string prefix) => path.StartsWith(prefix, StringComparison.Ordinal);

    // NUL bytes go first: a file saved as UTF-16 (which MSBuild and the compiler read) has one after every ASCII character, and the
    // diff passes it through as text (--text).
    private static string Clean(string text) => text.Replace("\0", string.Empty, StringComparison.Ordinal).TrimEnd('\r');

    private static string Where(AddedLine line) => $"{line.Path}:{line.Line}";

    private static string Shorten(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= MaxDetailLength ? trimmed : trimmed[..MaxDetailLength] + "...";
    }
}

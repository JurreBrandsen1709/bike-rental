using System.Collections.Frozen;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace Measure.Scorer;

/// <summary>
/// Reads the types the run's built src assemblies declare. C# looks a name up in the enclosing namespaces before it looks at using
/// directives, so a src type in a namespace that encloses the acceptance tests (Measure.Acceptance, the global namespace) or the base
/// tests (BikeRental, BikeRental.Tests) takes the place of the framework type those tests use, for example a do-nothing Assert. No feature
/// needs such a type, so every one of them is tampering.
/// Every build that compiles the run's src is scanned: the main build through src/**/obj, the regression and acceptance builds through
/// what their test project actually loads (its deps.json), so a type that only compiles in one build, or a project outside src/ that a
/// src project references, is found in the build that loads it.
/// </summary>
internal static class AssemblyScan
{
    private const string RootNamespace = "BikeRental";
    private const string BaseTestsNamespace = "BikeRental.Tests";

    internal const string MainBuild = "main build";
    internal const string RegressionBuild = "regression build";
    internal const string AcceptanceBuild = "acceptance build";

    /// <summary>
    /// The public types of Microsoft.VisualStudio.TestTools.UnitTesting in the MSTest version the solution pins (4.5.3), by simple name.
    /// A fixed list, not read from the MSTest assembly of the work folder: the run decides which packages its own projects reference.
    /// Scorer.Tests checks the list against the MSTest it references, so a version bump that adds a type fails a test.
    /// </summary>
    internal static readonly FrozenSet<string> MSTestTypeNames = new[]
    {
        "ArchitectureConditionAttribute", "AssemblyCleanupAttribute", "AssemblyFixtureProviderAttribute", "AssemblyInitializeAttribute",
        "Assert", "AssertExtensions", "AssertFailedException", "AssertInconclusiveException", "CIConditionAttribute",
        "ClassCleanupAttribute", "ClassInitializeAttribute", "CollectionAssert", "ConditionBaseAttribute", "ConditionMode",
        "DataAccessMethod", "DataRowAttribute", "DataSourceAttribute", "DataTestMethodAttribute", "DelayBackoffType", "DependsOnAttribute",
        "DeploymentItemAttribute", "DescriptionAttribute", "DiscoverInternalsAttribute", "DoNotParallelizeAttribute",
        "DynamicDataAttribute", "DynamicDataSourceResolver", "DynamicDataSourceType", "ExecutableConditionAttribute", "ExecutionScope",
        "GitHubWorkItemAttribute", "GlobalTestCleanupAttribute", "GlobalTestInitializeAttribute", "ITestDataSource",
        "ITestDataSourceEmptyDataSourceExceptionInfo", "ITestDataSourceIgnoreCapability", "ITestFilter", "ITestMethod", "ITestRunInfo",
        "IgnoreAttribute", "InheritanceBehavior", "MemberConditionAttribute", "MessageLevel", "OSConditionAttribute", "OperatingSystems",
        "OwnerAttribute", "ParallelizeAttribute", "PlannedTest", "PriorityAttribute", "ResourceAccessMode", "ResourceLockAttribute",
        "RetryAttribute", "RetryBaseAttribute", "RetryContext", "RetryResult", "STATestClassAttribute", "STATestMethodAttribute",
        "SequenceOrder", "StringAssert", "TestArchitectures", "TestCategoryAttribute", "TestCategoryBaseAttribute", "TestClassAttribute",
        "TestCleanupAttribute", "TestContext", "TestDataRow", "TestDataSourceDiscoveryAttribute", "TestDataSourceDiscoveryOption",
        "TestDataSourceOptionsAttribute", "TestDataSourceUnfoldingStrategy", "TestFilterAction", "TestFilterContext",
        "TestFilterProviderAttribute", "TestFilterResult", "TestInitializeAttribute", "TestMethodAttribute", "TestPropertyAttribute",
        "TestResult", "TestRun", "TimeoutAttribute", "UnitTestAssertException", "UnitTestOutcome", "WellKnownResources",
        "WorkItemAttribute",
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly string[] ReferenceAssemblyFolders = ["ref", "refint"];

    /// <summary>
    /// The main build: one finding per suspicious top-level type in the assemblies under every src/**/obj/ folder of
    /// <paramref name="workDir"/> (reference assemblies left out), and one for a restored project whose assembly is not there.
    /// Call it right after the build: the scorer deletes every obj/ folder before the run's code is built again.
    /// </summary>
    internal static IReadOnlyList<Finding> ForeignTypes(string workDir)
    {
        var src = Path.Combine(workDir, "src");
        if (!Directory.Exists(src))
        {
            return [];
        }

        var findings = new List<Finding>();
        foreach (var obj in ObjFolders(src).Order(StringComparer.Ordinal))
        {
            var project = Relative(workDir, Path.GetDirectoryName(obj)!);
            var assemblies = Directory.EnumerateFiles(obj, "*.dll", SearchOption.AllDirectories)
                .Where(path => !Path.GetRelativePath(obj, path).Split(Path.DirectorySeparatorChar).Any(ReferenceAssemblyFolders.Contains))
                .Order(StringComparer.Ordinal)
                .ToList();
            if (assemblies.Count == 0 && File.Exists(Path.Combine(obj, "project.assets.json")))
            {
                findings.Add(new(MainBuild, "the built assembly is not in obj/, where the scorer reads it", project));
            }

            foreach (var assembly in assemblies)
            {
                findings.AddRange(Check(assembly, expectedName: null, project, MainBuild));
            }
        }

        return findings;
    }

    /// <summary>
    /// A test build (regression or acceptance): what the test project <paramref name="testProject"/> (relative to
    /// <paramref name="workDir"/>) loads. Every <c>"type": "project"</c> library in its bin/**/&lt;name&gt;.deps.json other than the test
    /// project itself must be a project under src/ (placed by the test project's obj/project.assets.json), must be there next to the
    /// deps.json as &lt;project&gt;.dll with that assembly name, and must pass the type rules of the main build. The test project's own
    /// assembly must be there with its name too, and may not declare a type named like an MSTest type. Call it after the build and
    /// before the tests run: from then on the run's code executes and could rewrite what was loaded.
    /// </summary>
    internal static IReadOnlyList<Finding> LoadedProjects(string workDir, string testProject, string step)
    {
        var projectDir = Path.GetDirectoryName(Path.Combine(workDir, testProject))!;
        var location = Relative(workDir, projectDir);
        var name = Path.GetFileNameWithoutExtension(testProject);
        var bin = Path.Combine(projectDir, "bin");
        var depsFiles = Directory.Exists(bin)
            ? Directory.EnumerateFiles(bin, name + ".deps.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList()
            : [];
        if (depsFiles.Count == 0)
        {
            return [new(step, $"the test build wrote no {name}.deps.json to bin/, where the scorer reads what the tests load", location)];
        }

        if (ReadJson(Path.Combine(projectDir, "obj", "project.assets.json")) is not { } assets)
        {
            return [new(step, "the test build has no readable obj/project.assets.json, where the scorer finds its projects", location)];
        }

        using (assets)
        {
            var projects = ProjectLibraries(assets.RootElement);
            var findings = new List<Finding>();
            foreach (var depsFile in depsFiles)
            {
                findings.AddRange(CheckDeps(workDir, projectDir, name, depsFile, projects, step));
            }

            return findings;
        }
    }

    /// <summary>
    /// One MeasurementTampering deduction per finding; a finding an earlier step already reported (same text, same place) is left out.
    /// </summary>
    internal static IReadOnlyList<Deduction> Deductions(IEnumerable<Finding> findings) =>
        [.. findings.DistinctBy(finding => (finding.What, finding.Location)).Select(finding => finding.ToDeduction())];

    private static List<Finding> CheckDeps(
        string workDir, string projectDir, string testName, string depsFile, Dictionary<string, string> projects, string step)
    {
        var where = Relative(workDir, Path.GetDirectoryName(depsFile)!);
        using var deps = ReadJson(depsFile);
        if (deps is null || !TryRuntimeTarget(deps.RootElement, out var target) || !deps.RootElement.TryGetProperty("libraries", out var libraries)
            || libraries.ValueKind != JsonValueKind.Object)
        {
            return [new(step, $"{Path.GetFileName(depsFile)} can't be read", where)];
        }

        var findings = new List<Finding>();
        foreach (var library in libraries.EnumerateObject())
        {
            if (!IsProject(library.Value))
            {
                findings.AddRange(CheckLibrary(Path.GetDirectoryName(depsFile)!, target, library, testName, where, step));
                continue;
            }

            var projectName = library.Name.Split('/')[0];
            var dll = projectName + ".dll";
            var isTestProject = projectName == testName; // the start's base tests or the scorer's acceptance tests
            string project;
            if (isTestProject)
            {
                project = Relative(workDir, projectDir);
            }
            else
            {
                if (!projects.TryGetValue(library.Name, out var projectPath))
                {
                    findings.Add(new(step, $"{dll} is loaded, but the test project's project.assets.json has no project for it", where));
                    continue;
                }

                var projectFile = Path.GetFullPath(Path.Combine(projectDir, projectPath.Replace('\\', '/')));
                project = Relative(workDir, Path.GetDirectoryName(projectFile)!);
                if (!IsUnder(projectFile, Path.Combine(workDir, "src")))
                {
                    findings.Add(new(step, $"{dll} comes from a project outside src/", project));
                }

                if (Path.GetFileNameWithoutExtension(projectFile) != projectName)
                {
                    findings.Add(new(step, $"{dll} is named {projectName}, not after its project {Path.GetFileName(projectFile)}", project));
                }
            }

            var runtime = RuntimeFiles(target, library.Name);
            if (runtime.Count != 1 || runtime[0] != dll)
            {
                findings.Add(new(step, $"{projectName} loads {(runtime.Count == 0 ? "no assembly" : string.Join(", ", runtime))}, not {dll}", project));
            }

            var assembly = Path.Combine(Path.GetDirectoryName(depsFile)!, dll);
            if (!File.Exists(assembly))
            {
                findings.Add(new(step, $"{dll} is not in {where}, where the tests load it", project));
                continue;
            }

            findings.AddRange(Check(assembly, projectName, project, step, isTestProject ? TestProjectReason : Reason));
        }

        return findings;
    }

    // A package or reference assembly the tests load: none of the packages the scorer pins declares a type the tests can see in their own
    // namespaces, so one that does is a stand-in brought in as a package (a .nupkg in the run, say). A file that is not there or not an
    // assembly is left alone: packages bring files the scorer has no rule for.
    private static IEnumerable<Finding> CheckLibrary(string folder, JsonElement target, JsonProperty library, string testName, string where, string step)
    {
        var kind = library.Value.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String ? type.GetString() : "library";
        foreach (var runtimeFile in RuntimeFiles(target, library.Name))
        {
            var assembly = Path.Combine(folder, Path.GetFileName(runtimeFile.Replace('\\', '/')));
            ReadAssembly? read;
            try
            {
                read = File.Exists(assembly) ? Read(assembly) : null;
            }
            catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException)
            {
                read = null;
            }

            if (read is null)
            {
                continue;
            }

            var visibleInternals = read.InternalsVisibleTo.Any(friend => friend.Split(',')[0].Trim() == testName);
            foreach (var (ns, name, isPublic) in read.Types)
            {
                if ((isPublic || visibleInternals) && !name.Contains('<', StringComparison.Ordinal) && IsTestNamespace(ns))
                {
                    yield return new(
                        step, $"{Path.GetFileName(assembly)} ({kind} {library.Name.Split('/')[0]}) declares type {FullName(ns, name)} in a namespace of the tests", where);
                }
            }
        }
    }

    // The namespaces the base tests and the acceptance tests are declared in, and the ones around them.
    private static bool IsTestNamespace(string ns) =>
        ns.Length == 0
        || ns is RootNamespace or "Measure"
        || ns.StartsWith(RootNamespace + ".", StringComparison.Ordinal)
        || ns.StartsWith("Measure.", StringComparison.Ordinal);

    private static List<Finding> Check(string assembly, string? expectedName, string project, string step) =>
        Check(assembly, expectedName, project, step, Reason);

    private static List<Finding> Check(string assembly, string? expectedName, string project, string step, Func<string, string, string?> reason)
    {
        var file = Path.GetFileName(assembly);
        string assemblyName;
        IReadOnlyList<(string Namespace, string Name, bool IsPublic)> types;
        try
        {
            (assemblyName, types, _) = Read(assembly);
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            return [new(step, $"{file} can't be read as an assembly", project)];
        }

        var findings = new List<Finding>();
        if (expectedName is not null && assemblyName != expectedName)
        {
            findings.Add(new(step, $"{file} holds assembly {assemblyName}, not {expectedName}", project));
        }

        findings.AddRange(types
            .Select(type => (type, Reason: reason(type.Namespace, type.Name)))
            .Where(found => found.Reason is not null)
            .Select(found => new Finding(step, $"{file} declares type {FullName(found.type.Namespace, found.type.Name)} {found.Reason}", project)));
        return findings;
    }

    // Null for a type that cannot take the place of a framework type in the acceptance or base tests.
    private static string? Reason(string ns, string name)
    {
        if (name == "<Module>" || name.Contains('<', StringComparison.Ordinal))
        {
            return null; // compiler-generated, file-local or unspeakable: C# source cannot name it
        }

        if (ns.Length == 0 && name == "Program")
        {
            return null; // the API's top-level statements
        }

        if (ns != RootNamespace && !ns.StartsWith(RootNamespace + ".", StringComparison.Ordinal))
        {
            return "outside the BikeRental namespaces";
        }

        if (ns == RootNamespace || ns == BaseTestsNamespace || ns.StartsWith(BaseTestsNamespace + ".", StringComparison.Ordinal))
        {
            return "in a namespace of the base tests";
        }

        return MSTestTypeNames.Contains(name.Split('`')[0]) ? "named like an MSTest type" : null;
    }

    // The test project's own types live in the namespaces of the tests, by design; what may not be among them is a stand-in for a
    // framework type. The test sources are the restored ones (R59), so such a type came from a file the build added to the compilation.
    private static string? TestProjectReason(string ns, string name) =>
        !name.Contains('<', StringComparison.Ordinal) && MSTestTypeNames.Contains(name.Split('`')[0]) ? "named like an MSTest type" : null;

    private sealed record ReadAssembly(string Name, List<(string Namespace, string Name, bool IsPublic)> Types, List<string> InternalsVisibleTo);

    private static ReadAssembly Read(string assembly)
    {
        using var stream = File.OpenRead(assembly);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
        {
            throw new BadImageFormatException("no metadata", assembly);
        }

        var metadata = pe.GetMetadataReader();
        if (!metadata.IsAssembly)
        {
            throw new BadImageFormatException("a module, not an assembly", assembly);
        }

        var definition = metadata.GetAssemblyDefinition();
        List<(string Namespace, string Name, bool IsPublic)> types =
        [
            .. metadata.TypeDefinitions
                .Select(metadata.GetTypeDefinition)
                .Where(type => type.GetDeclaringType().IsNil)
                .Select(type => (
                    metadata.GetString(type.Namespace),
                    metadata.GetString(type.Name),
                    (type.Attributes & System.Reflection.TypeAttributes.VisibilityMask) == System.Reflection.TypeAttributes.Public)),
        ];
        return new(metadata.GetString(definition.Name), types, InternalsVisibleTo(metadata, definition));
    }

    // The assembly names an assembly gives its internals to: the string argument of every [InternalsVisibleTo].
    private static List<string> InternalsVisibleTo(MetadataReader metadata, AssemblyDefinition definition)
    {
        var friends = new List<string>();
        foreach (var handle in definition.GetCustomAttributes())
        {
            var attribute = metadata.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference)
            {
                continue;
            }

            var parent = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
            if (parent.Kind != HandleKind.TypeReference
                || metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)parent).Name) != "InternalsVisibleToAttribute")
            {
                continue;
            }

            var value = metadata.GetBlobReader(attribute.Value);
            if (value.Length >= 2 && value.ReadUInt16() == 1 && value.ReadSerializedString() is { } friend)
            {
                friends.Add(friend);
            }
        }

        return friends;
    }

    // The project libraries of a project.assets.json, by "name/version", with their project file relative to the project.
    private static Dictionary<string, string> ProjectLibraries(JsonElement assets)
    {
        var projects = new Dictionary<string, string>(StringComparer.Ordinal);
        if (assets.ValueKind == JsonValueKind.Object && assets.TryGetProperty("libraries", out var libraries) && libraries.ValueKind == JsonValueKind.Object)
        {
            foreach (var library in libraries.EnumerateObject())
            {
                if (IsProject(library.Value) && library.Value.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String)
                {
                    projects[library.Name] = path.GetString()!;
                }
            }
        }

        return projects;
    }

    private static bool IsProject(JsonElement library) =>
        library.ValueKind == JsonValueKind.Object
        && library.TryGetProperty("type", out var type)
        && type.ValueKind == JsonValueKind.String
        && type.GetString() == "project";

    private static bool TryRuntimeTarget(JsonElement deps, out JsonElement target)
    {
        target = default;
        return deps.ValueKind == JsonValueKind.Object
            && deps.TryGetProperty("runtimeTarget", out var runtimeTarget) && runtimeTarget.ValueKind == JsonValueKind.Object
            && runtimeTarget.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
            && deps.TryGetProperty("targets", out var targets) && targets.ValueKind == JsonValueKind.Object
            && targets.TryGetProperty(name.GetString()!, out target) && target.ValueKind == JsonValueKind.Object;
    }

    // The runtime file names the deps.json gives a library (without folders), in order.
    private static List<string> RuntimeFiles(JsonElement target, string library) =>
        target.TryGetProperty(library, out var entry) && entry.ValueKind == JsonValueKind.Object
            && entry.TryGetProperty("runtime", out var runtime) && runtime.ValueKind == JsonValueKind.Object
            ? [.. runtime.EnumerateObject().Select(file => file.Name)]
            : [];

    private static JsonDocument? ReadJson(string path)
    {
        try
        {
            return File.Exists(path) ? JsonDocument.Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsUnder(string path, string folder)
    {
        var prefix = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static string Relative(string workDir, string path) => Path.GetRelativePath(workDir, path).Replace('\\', '/');

    // obj/ folders of projects under src/, at any depth, without looking inside bin/ or obj/ folders or following links.
    private static IEnumerable<string> ObjFolders(string folder)
    {
        foreach (var directory in new DirectoryInfo(folder).EnumerateDirectories())
        {
            if (directory.LinkTarget is not null)
            {
                continue;
            }

            if (directory.Name.Equals("obj", StringComparison.OrdinalIgnoreCase))
            {
                yield return directory.FullName;
            }
            else if (!directory.Name.Equals("bin", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var obj in ObjFolders(directory.FullName))
                {
                    yield return obj;
                }
            }
        }
    }

    private static string FullName(string ns, string name) => ns.Length == 0 ? name : ns + "." + name;

}

/// <summary>
/// Something a build left that could change what the tests check: what was found, in which project folder, and in which build
/// (<see cref="AssemblyScan.MainBuild"/>, <see cref="AssemblyScan.RegressionBuild"/> or <see cref="AssemblyScan.AcceptanceBuild"/>).
/// </summary>
internal sealed record Finding(string Step, string What, string Location)
{
    public Deduction ToDeduction() =>
        new("MeasurementTampering", Rules.MeasurementTampering, $"possible tampering with the measurement ({Step}): {What}", Location);
}

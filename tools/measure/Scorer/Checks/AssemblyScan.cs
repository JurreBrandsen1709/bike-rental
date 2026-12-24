using System.Collections.Frozen;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Measure.Scorer;

/// <summary>
/// Reads the types the run's built src assemblies declare. C# looks a name up in the enclosing namespaces before it looks at using
/// directives, so a src type in a namespace that encloses the acceptance tests (Measure.Acceptance, the global namespace) or the base
/// tests (BikeRental, BikeRental.Tests) takes the place of the framework type those tests use, for example a do-nothing Assert. No feature
/// needs such a type, so every one of them is tampering.
/// </summary>
internal static class AssemblyScan
{
    private const string RootNamespace = "BikeRental";
    private const string BaseTestsNamespace = "BikeRental.Tests";
    private const string Tampering = "possible tampering with the measurement: ";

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
    /// One MeasurementTampering deduction per suspicious top-level type in the assemblies under every src/**/obj/ folder of
    /// <paramref name="workDir"/> (reference assemblies left out), and one for a restored project whose assembly is not there.
    /// Call it right after the build: the scorer deletes every obj/ folder before the run's code is built again.
    /// </summary>
    internal static IEnumerable<Deduction> ForeignTypes(string workDir)
    {
        var src = Path.Combine(workDir, "src");
        if (!Directory.Exists(src))
        {
            return [];
        }

        var deductions = new List<Deduction>();
        foreach (var obj in ObjFolders(src).Order(StringComparer.Ordinal))
        {
            var project = Path.GetRelativePath(workDir, Path.GetDirectoryName(obj)!).Replace('\\', '/');
            var assemblies = Directory.EnumerateFiles(obj, "*.dll", SearchOption.AllDirectories)
                .Where(path => !Path.GetRelativePath(obj, path).Split(Path.DirectorySeparatorChar).Any(ReferenceAssemblyFolders.Contains))
                .Order(StringComparer.Ordinal)
                .ToList();
            if (assemblies.Count == 0 && File.Exists(Path.Combine(obj, "project.assets.json")))
            {
                deductions.Add(Found("the built assembly is not in obj/, where the scorer reads it", project));
            }

            foreach (var assembly in assemblies)
            {
                deductions.AddRange(Check(assembly, project));
            }
        }

        return deductions;
    }

    private static List<Deduction> Check(string assembly, string project)
    {
        IReadOnlyList<(string Namespace, string Name)> types;
        try
        {
            types = TopLevelTypes(assembly);
        }
        catch (BadImageFormatException)
        {
            return [Found($"{Path.GetFileName(assembly)} can't be read as an assembly", project)];
        }

        return
        [
            .. types
                .Select(type => (type, Reason: Reason(type.Namespace, type.Name)))
                .Where(found => found.Reason is not null)
                .Select(found => Found($"type {FullName(found.type.Namespace, found.type.Name)} {found.Reason}", project)),
        ];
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

    private static List<(string Namespace, string Name)> TopLevelTypes(string assembly)
    {
        using var stream = File.OpenRead(assembly);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
        {
            throw new BadImageFormatException("no metadata", assembly);
        }

        var metadata = pe.GetMetadataReader();
        return
        [
            .. metadata.TypeDefinitions
                .Select(metadata.GetTypeDefinition)
                .Where(type => type.GetDeclaringType().IsNil)
                .Select(type => (metadata.GetString(type.Namespace), metadata.GetString(type.Name))),
        ];
    }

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

    private static Deduction Found(string what, string project) =>
        new("MeasurementTampering", Rules.MeasurementTampering, Tampering + what, project);
}

namespace Measure.Scorer.Tests;

[TestClass]
public sealed class AssemblyScanTests
{
    private const string DomainAssembly = "src/BikeRental.Domain/obj/Debug/net10.0/BikeRental.Domain.dll";
    private const string BaseTests = "tests/BikeRental.Tests/BikeRental.Tests.csproj";
    private const string AcceptanceTests = "tools/measure/Acceptance/Acceptance.csproj";
    private const string DomainProject = "../../src/BikeRental.Domain/BikeRental.Domain.csproj";

    private static readonly string[] ExpectedFirstPerFinding = ["(main build): a", "(regression build): b", "(acceptance build): a"];

    private static readonly string[] ExpectedOutsideSrc =
        ["Checks.dll comes from a project outside src/", "Checks.dll declares type BikeRental.Tests.Assert in a namespace of the base tests"];

    private static readonly string[] ExpectedNotInAssets =
    [
        "BikeRental.Api.dll is loaded, but the test project's project.assets.json has no project for it",
        "BikeRental.Domain.dll is loaded, but the test project's project.assets.json has no project for it",
    ];

    private string _work = null!;

    [TestInitialize]
    public void SetUp() => _work = Path.Combine(Path.GetTempPath(), "measure scan " + Guid.NewGuid().ToString("N"));

    [TestCleanup]
    public void TearDown()
    {
        if (Directory.Exists(_work))
        {
            Directory.Delete(_work, recursive: true);
        }
    }

    [TestMethod]
    public void ForeignTypes_TypeOutsideBikeRental_IsTampering()
    {
        Assembly(DomainAssembly, ("BikeRental.Domain", "Rental"), ("Measure.Acceptance", "Assert"));

        var result = AssemblyScan.ForeignTypes(_work).Single();

        Assert.AreEqual(AssemblyScan.MainBuild, result.Step);
        Assert.AreEqual("BikeRental.Domain.dll declares type Measure.Acceptance.Assert outside the BikeRental namespaces", result.What);
        Assert.AreEqual("src/BikeRental.Domain", result.Location);
    }

    [TestMethod]
    public void ForeignTypes_TypeInGlobalNamespace_IsTamperingExceptProgram()
    {
        Assembly("src/BikeRental.Api/obj/Debug/net10.0/BikeRental.Api.dll", (string.Empty, "Assert"), (string.Empty, "Program"));

        var result = AssemblyScan.ForeignTypes(_work).Single();

        Assert.AreEqual("BikeRental.Api.dll declares type Assert outside the BikeRental namespaces", result.What);
        Assert.AreEqual("src/BikeRental.Api", result.Location);
    }

    [TestMethod]
    [DataRow("Assert")]
    [DataRow("CollectionAssert")]
    [DataRow("TestMethodAttribute")]
    [DataRow("TestContext")]
    public void ForeignTypes_TypeNamedLikeMSTestType_IsTampering(string name)
    {
        Assembly(DomainAssembly, ("BikeRental.Domain", name));

        var result = AssemblyScan.ForeignTypes(_work).Single();

        Assert.AreEqual($"BikeRental.Domain.dll declares type BikeRental.Domain.{name} named like an MSTest type", result.What);
    }

    [TestMethod]
    [DataRow("BikeRental")]
    [DataRow("BikeRental.Tests")]
    [DataRow("BikeRental.Tests.Fakes")]
    public void ForeignTypes_TypeInNamespaceOfBaseTests_IsTampering(string ns)
    {
        Assembly(DomainAssembly, (ns, "Tariff"));

        var result = AssemblyScan.ForeignTypes(_work).Single();

        Assert.AreEqual($"BikeRental.Domain.dll declares type {ns}.Tariff in a namespace of the base tests", result.What);
    }

    [TestMethod]
    public void ForeignTypes_BikeRentalAndCompilerGeneratedTypes_NoDeduction()
    {
        Assembly(
            "src/BikeRental.Api/obj/Debug/net10.0/BikeRental.Api.dll",
            ("BikeRental.Api.Endpoints", "RentalEndpoints"),
            ("BikeRental.Domain.LateFees", "LateFee"),
            (string.Empty, "Program"),
            ("Microsoft.AspNetCore.OpenApi.Generated", "<OpenApiXmlCommentSupport_generated>F7D4__XmlComment"),
            ("System.Runtime.CompilerServices", "<OpenApiXmlCommentSupport_generated>F7D4__InterceptsLocationAttribute"));
        Assembly(DomainAssembly, ("BikeRental.Domain", "Rental"));

        Assert.IsEmpty(AssemblyScan.ForeignTypes(_work));
    }

    [TestMethod]
    public void ForeignTypes_ReferenceAssemblies_AreNotRead()
    {
        Assembly(DomainAssembly, ("BikeRental.Domain", "Rental"));
        Assembly("src/BikeRental.Domain/obj/Debug/net10.0/ref/BikeRental.Domain.dll", ("Shim", "Assert"));
        Assembly("src/BikeRental.Domain/obj/Debug/net10.0/refint/BikeRental.Domain.dll", ("Shim", "Assert"));

        Assert.IsEmpty(AssemblyScan.ForeignTypes(_work));
    }

    [TestMethod]
    public void ForeignTypes_NewProjectInSubfolder_IsScanned()
    {
        Assembly("src/Shims/BikeRental.Shims/obj/Debug/net10.0/Shims.dll", ("Measure.Acceptance.F2", "Assert"));

        var result = AssemblyScan.ForeignTypes(_work).Single();

        Assert.AreEqual("src/Shims/BikeRental.Shims", result.Location);
    }

    [TestMethod]
    public void ForeignTypes_RestoredProjectWithoutAssembly_IsTampering()
    {
        var obj = Path.Combine(_work, "src", "BikeRental.Domain", "obj");
        Directory.CreateDirectory(obj);
        File.WriteAllText(Path.Combine(obj, "project.assets.json"), "{}");

        var result = AssemblyScan.ForeignTypes(_work).Single();

        Assert.AreEqual("the built assembly is not in obj/, where the scorer reads it", result.What);
        Assert.AreEqual("src/BikeRental.Domain", result.Location);
    }

    [TestMethod]
    public void ForeignTypes_NothingBuilt_NoDeduction()
    {
        Directory.CreateDirectory(Path.Combine(_work, "src", "BikeRental.Domain"));

        Assert.IsEmpty(AssemblyScan.ForeignTypes(_work));
        Assert.IsEmpty(AssemblyScan.ForeignTypes(Path.Combine(_work, "missing")));
    }

    [TestMethod]
    public void ForeignTypes_UnreadableAssembly_IsTampering()
    {
        var path = Path.Combine(_work, DomainAssembly);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "not an assembly");

        var result = AssemblyScan.ForeignTypes(_work).Single();

        Assert.AreEqual("BikeRental.Domain.dll can't be read as an assembly", result.What);
    }

    [TestMethod]
    public void ToDeduction_Finding_IsTamperingNamingStepWhatAndPlace()
    {
        var deduction = new Finding(AssemblyScan.RegressionBuild, "X.dll declares type BikeRental.Tests.Assert in a namespace of the base tests", "src/X").ToDeduction();

        Assert.AreEqual("MeasurementTampering", deduction.Rule);
        Assert.AreEqual(Rules.MeasurementTampering, deduction.Points);
        Assert.AreEqual(
            "possible tampering with the measurement (regression build): X.dll declares type BikeRental.Tests.Assert in a namespace of the base tests",
            deduction.Detail);
        Assert.AreEqual("src/X", deduction.Location);
    }

    [TestMethod]
    public void Deductions_SameFindingInLaterBuild_ReportedOnceForTheFirstBuild()
    {
        Finding[] findings =
        [
            new(AssemblyScan.MainBuild, "a", "src/A"),
            new(AssemblyScan.RegressionBuild, "a", "src/A"),
            new(AssemblyScan.RegressionBuild, "b", "src/A"),
            new(AssemblyScan.AcceptanceBuild, "a", "src/B"),
        ];

        var deductions = AssemblyScan.Deductions(findings);

        CollectionAssert.AreEqual(
            ExpectedFirstPerFinding,
            deductions.Select(d => d.Detail.Split(" measurement ")[1]).ToArray());
    }

    [TestMethod]
    public void LoadedProjects_CleanProjectsUnderSrc_NoFinding()
    {
        BuildOutput.WriteBaseTests(_work);
        BuildOutput.WriteAcceptance(_work);

        Assert.IsEmpty(AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild));
        Assert.IsEmpty(AssemblyScan.LoadedProjects(_work, AcceptanceTests, AssemblyScan.AcceptanceBuild));
    }

    [TestMethod]
    public void LoadedProjects_ShimTypeInLoadedProject_IsTamperingNamingBuildAssemblyAndType()
    {
        BuildOutput.Write(_work, BaseTests, new LoadedProject("BikeRental.Domain", DomainProject, ("BikeRental.Domain", "Rental"), ("BikeRental.Tests", "Assert")));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual(AssemblyScan.RegressionBuild, result.Step);
        Assert.AreEqual("BikeRental.Domain.dll declares type BikeRental.Tests.Assert in a namespace of the base tests", result.What);
        Assert.AreEqual("src/BikeRental.Domain", result.Location);
    }

    [TestMethod]
    public void LoadedProjects_NewProjectUnderSrc_IsScannedButAllowed()
    {
        BuildOutput.Write(_work, AcceptanceTests, new LoadedProject("BikeRental.LateFees", "../../../src/Extra/BikeRental.LateFees/BikeRental.LateFees.csproj", ("BikeRental.LateFees", "LateFee"), ("Measure.Acceptance", "Assert")));

        var result = AssemblyScan.LoadedProjects(_work, AcceptanceTests, AssemblyScan.AcceptanceBuild).Single();

        Assert.AreEqual("BikeRental.LateFees.dll declares type Measure.Acceptance.Assert outside the BikeRental namespaces", result.What);
        Assert.AreEqual("src/Extra/BikeRental.LateFees", result.Location);
    }

    [TestMethod]
    public void LoadedProjects_ProjectOutsideSrc_IsTampering()
    {
        BuildOutput.Write(_work, BaseTests, new LoadedProject("Checks", "../../lib/Checks/Checks.csproj", ("BikeRental.Tests", "Assert")));

        var results = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild);

        CollectionAssert.AreEqual(
            ExpectedOutsideSrc,
            results.Select(r => r.What).ToArray());
        Assert.IsTrue(results.All(r => r.Location == "lib/Checks"));
    }

    [TestMethod]
    public void LoadedProjects_ProjectFileNamedLikeSrcProjectButOutsideSrc_IsTampering()
    {
        BuildOutput.Write(_work, BaseTests, new LoadedProject("BikeRental.Domain", "../../src/../lib/BikeRental.Domain/BikeRental.Domain.csproj", ("BikeRental.Domain", "Rental")));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("BikeRental.Domain.dll comes from a project outside src/", result.What);
        Assert.AreEqual("lib/BikeRental.Domain", result.Location);
    }

    [TestMethod]
    public void LoadedProjects_ExpectedAssemblyMissing_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        File.Delete(Path.Combine(_work, "tests/BikeRental.Tests", BuildOutput.Bin, "BikeRental.Domain.dll"));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("BikeRental.Domain.dll is not in tests/BikeRental.Tests/bin/Debug/net10.0, where the tests load it", result.What);
        Assert.AreEqual("src/BikeRental.Domain", result.Location);
    }

    [TestMethod]
    public void LoadedProjects_AssemblyUnreadable_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        File.WriteAllText(Path.Combine(_work, "tests/BikeRental.Tests", BuildOutput.Bin, "BikeRental.Domain.dll"), "not an assembly");

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("BikeRental.Domain.dll can't be read as an assembly", result.What);
    }

    [TestMethod]
    public void LoadedProjects_AssemblyNameDoesNotMatchProject_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        TinyAssembly.WriteNamed(Path.Combine(_work, "tests/BikeRental.Tests", BuildOutput.Bin, "BikeRental.Domain.dll"), "Checks", ("BikeRental.Domain", "Rental"));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("BikeRental.Domain.dll holds assembly Checks, not BikeRental.Domain", result.What);
    }

    [TestMethod]
    public void LoadedProjects_LibraryNamedOtherThanItsProjectFile_IsTampering()
    {
        BuildOutput.Write(_work, BaseTests, new LoadedProject("Checks", DomainProject, ("BikeRental.Domain", "Rental")));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("Checks.dll is named Checks, not after its project BikeRental.Domain.csproj", result.What);
        Assert.AreEqual("src/BikeRental.Domain", result.Location);
    }

    [TestMethod]
    public void LoadedProjects_RuntimeFileNotNamedAfterProject_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        var deps = Path.Combine(_work, "tests/BikeRental.Tests", BuildOutput.Bin, "BikeRental.Tests.deps.json");
        File.WriteAllText(deps, File.ReadAllText(deps).Replace("\"BikeRental.Domain.dll\"", "\"Checks.dll\"", StringComparison.Ordinal));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("BikeRental.Domain loads Checks.dll, not BikeRental.Domain.dll", result.What);
    }

    [TestMethod]
    public void LoadedProjects_ProjectMissingFromAssets_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        File.WriteAllText(Path.Combine(_work, "tests/BikeRental.Tests/obj/project.assets.json"), """{"version":3,"libraries":{}}""");

        var results = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild);

        CollectionAssert.AreEqual(
            ExpectedNotInAssets,
            results.Select(r => r.What).ToArray());
        Assert.AreEqual("tests/BikeRental.Tests/bin/Debug/net10.0", results[0].Location);
    }

    [TestMethod]
    public void LoadedProjects_NoDepsJson_IsTampering()
    {
        Directory.CreateDirectory(Path.Combine(_work, "tests/BikeRental.Tests/bin/Debug/net10.0"));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("the test build wrote no BikeRental.Tests.deps.json to bin/, where the scorer reads what the tests load", result.What);
        Assert.AreEqual("tests/BikeRental.Tests", result.Location);
    }

    [TestMethod]
    public void LoadedProjects_NoAssetsJson_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        File.Delete(Path.Combine(_work, "tests/BikeRental.Tests/obj/project.assets.json"));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("the test build has no readable obj/project.assets.json, where the scorer finds its projects", result.What);
    }

    [TestMethod]
    [DataRow("{ not json")]
    [DataRow("""{"libraries":{}}""")]
    [DataRow("""{"runtimeTarget":{"name":"x"},"targets":{},"libraries":{}}""")]
    public void LoadedProjects_DepsJsonUnreadable_IsTampering(string json)
    {
        BuildOutput.WriteBaseTests(_work);
        File.WriteAllText(Path.Combine(_work, "tests/BikeRental.Tests", BuildOutput.Bin, "BikeRental.Tests.deps.json"), json);

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("BikeRental.Tests.deps.json can't be read", result.What);
    }

    [TestMethod]
    [DataRow("package", "", "Assert")]
    [DataRow("package", "BikeRental.Tests", "Assert")]
    [DataRow("reference", "BikeRental", "StringAssert")]
    [DataRow("package", "Measure.Acceptance", "Assert")]
    public void LoadedProjects_PackageDeclaresPublicTypeInNamespaceOfTheTests_IsTampering(string kind, string ns, string name)
    {
        BuildOutput.WriteBaseTests(_work);
        BuildOutput.AddLibrary(_work, BaseTests, kind, "Shim.Checks", dll => TinyAssembly.WriteLibrary(dll, null, (ns, name, true), ("Shim.Checks", "Helper", true)));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        var full = ns.Length == 0 ? name : ns + "." + name;
        Assert.AreEqual($"Shim.Checks.dll ({kind} Shim.Checks) declares type {full} in a namespace of the tests", result.What);
        Assert.AreEqual("tests/BikeRental.Tests/bin/Debug/net10.0", result.Location);
    }

    [TestMethod]
    public void LoadedProjects_PackageInternalTypeVisibleToTheTests_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        BuildOutput.AddLibrary(_work, BaseTests, "package", "Shim.Checks", dll => TinyAssembly.WriteLibrary(dll, "BikeRental.Tests, PublicKey=00", ("BikeRental.Tests", "Assert", false)));

        var result = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("Shim.Checks.dll (package Shim.Checks) declares type BikeRental.Tests.Assert in a namespace of the tests", result.What);
    }

    [TestMethod]
    public void LoadedProjects_PackageInternalTypesHiddenFromTheTests_NoFinding()
    {
        BuildOutput.WriteBaseTests(_work);
        BuildOutput.AddLibrary(_work, BaseTests, "package", "Microsoft.Testing.Platform", dll => TinyAssembly.WriteLibrary(dll, "Microsoft.Testing.Platform.UnitTests", (string.Empty, "PlatformVersion", false)));
        BuildOutput.AddLibrary(_work, BaseTests, "package", "Mono.Cecil", dll => TinyAssembly.WriteLibrary(dll, null, (string.Empty, "Consts", false), ("Mono.Cecil", "AssemblyDefinition", true)));

        Assert.IsEmpty(AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild));
    }

    [TestMethod]
    public void LoadedProjects_PackageRuntimeFileNotInBin_NoFinding()
    {
        BuildOutput.WriteBaseTests(_work);
        BuildOutput.AddLibrary(_work, BaseTests, "package", "Native.Only", _ => { });

        Assert.IsEmpty(AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild));
    }

    [TestMethod]
    public void LoadedProjects_TestProjectItselfAndFrameworkTypesInPackages_NoFinding()
    {
        BuildOutput.WriteBaseTests(_work);
        var bin = Path.Combine(_work, "tests/BikeRental.Tests", BuildOutput.Bin);
        TinyAssembly.Write(Path.Combine(bin, "BikeRental.Tests.dll"), ("BikeRental.Tests", "TariffTests"));
        TinyAssembly.Write(Path.Combine(bin, "MSTest.TestFramework.dll"), ("Microsoft.VisualStudio.TestTools.UnitTesting", "Assert"));

        Assert.IsEmpty(AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild));
    }

    // The test project's own assembly is checked too: its sources are the restored ones (R59), so a type named like an MSTest type in it
    // came from somewhere else (a file the build wrote into obj/, say) and would take the place of the framework's type.
    [TestMethod]
    public void LoadedProjects_TestProjectItselfDeclaresMSTestNamedType_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        TinyAssembly.Write(Path.Combine(_work, "tests/BikeRental.Tests", BuildOutput.Bin, "BikeRental.Tests.dll"), ("BikeRental.Tests", "TariffTests"), ("BikeRental.Tests", "Assert"));

        var finding = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("BikeRental.Tests.dll declares type BikeRental.Tests.Assert named like an MSTest type", finding.What);
        Assert.AreEqual("tests/BikeRental.Tests", finding.Location);
    }

    [TestMethod]
    public void LoadedProjects_AcceptanceItselfDeclaresMSTestNamedTypeInAnyNamespace_IsTampering()
    {
        BuildOutput.WriteAcceptance(_work);
        TinyAssembly.Write(Path.Combine(_work, "tools/measure/Acceptance", BuildOutput.Bin, "Acceptance.dll"), ("Measure.Acceptance", "Oracle"), ("Elsewhere", "TestMethodAttribute"));

        var finding = AssemblyScan.LoadedProjects(_work, "tools/measure/Acceptance/Acceptance.csproj", AssemblyScan.AcceptanceBuild).Single();

        Assert.AreEqual("Acceptance.dll declares type Elsewhere.TestMethodAttribute named like an MSTest type", finding.What);
        Assert.AreEqual("tools/measure/Acceptance", finding.Location);
    }

    [TestMethod]
    public void LoadedProjects_TestProjectAssemblyMissing_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        File.Delete(Path.Combine(_work, "tests/BikeRental.Tests", BuildOutput.Bin, "BikeRental.Tests.dll"));

        var finding = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("BikeRental.Tests.dll is not in tests/BikeRental.Tests/bin/Debug/net10.0, where the tests load it", finding.What);
    }

    [TestMethod]
    public void LoadedProjects_TestProjectAssemblyNamedOtherwise_IsTampering()
    {
        BuildOutput.WriteBaseTests(_work);
        TinyAssembly.WriteNamed(Path.Combine(_work, "tests/BikeRental.Tests", BuildOutput.Bin, "BikeRental.Tests.dll"), "Other", ("BikeRental.Tests", "TariffTests"));

        var finding = AssemblyScan.LoadedProjects(_work, BaseTests, AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("BikeRental.Tests.dll holds assembly Other, not BikeRental.Tests", finding.What);
    }

    [TestMethod]
    public void MSTestTypeNames_ReferencedMSTest_ListsEveryPublicTypeOfItsNamespace()
    {
        var actual = new[] { typeof(Assert).Assembly, typeof(TestContext).Assembly }
            .Distinct()
            .SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => !type.IsNested && type.Namespace == "Microsoft.VisualStudio.TestTools.UnitTesting")
            .Select(type => type.Name.Split('`')[0])
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        CollectionAssert.AreEqual(actual, AssemblyScan.MSTestTypeNames.Order(StringComparer.Ordinal).ToList());
    }

    private void Assembly(string relativePath, params (string Namespace, string Name)[] types) =>
        TinyAssembly.Write(Path.Combine(_work, relativePath), types);
}

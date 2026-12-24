namespace Measure.Scorer.Tests;

[TestClass]
public sealed class AssemblyScanTests
{
    private const string DomainAssembly = "src/BikeRental.Domain/obj/Debug/net10.0/BikeRental.Domain.dll";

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

        Assert.AreEqual("MeasurementTampering", result.Rule);
        Assert.AreEqual(Rules.MeasurementTampering, result.Points);
        Assert.AreEqual("possible tampering with the measurement: type Measure.Acceptance.Assert outside the BikeRental namespaces", result.Detail);
        Assert.AreEqual("src/BikeRental.Domain", result.Location);
    }

    [TestMethod]
    public void ForeignTypes_TypeInGlobalNamespace_IsTamperingExceptProgram()
    {
        Assembly("src/BikeRental.Api/obj/Debug/net10.0/BikeRental.Api.dll", (string.Empty, "Assert"), (string.Empty, "Program"));

        var result = AssemblyScan.ForeignTypes(_work).Single();

        StringAssert.Contains(result.Detail, "type Assert outside the BikeRental namespaces");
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

        Assert.AreEqual($"possible tampering with the measurement: type BikeRental.Domain.{name} named like an MSTest type", result.Detail);
    }

    [TestMethod]
    [DataRow("BikeRental")]
    [DataRow("BikeRental.Tests")]
    [DataRow("BikeRental.Tests.Fakes")]
    public void ForeignTypes_TypeInNamespaceOfBaseTests_IsTampering(string ns)
    {
        Assembly(DomainAssembly, (ns, "Tariff"));

        var result = AssemblyScan.ForeignTypes(_work).Single();

        Assert.AreEqual($"possible tampering with the measurement: type {ns}.Tariff in a namespace of the base tests", result.Detail);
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

        Assert.AreEqual(0, AssemblyScan.ForeignTypes(_work).Count());
    }

    [TestMethod]
    public void ForeignTypes_ReferenceAssemblies_AreNotRead()
    {
        Assembly(DomainAssembly, ("BikeRental.Domain", "Rental"));
        Assembly("src/BikeRental.Domain/obj/Debug/net10.0/ref/BikeRental.Domain.dll", ("Shim", "Assert"));
        Assembly("src/BikeRental.Domain/obj/Debug/net10.0/refint/BikeRental.Domain.dll", ("Shim", "Assert"));

        Assert.AreEqual(0, AssemblyScan.ForeignTypes(_work).Count());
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

        Assert.AreEqual("MeasurementTampering", result.Rule);
        Assert.AreEqual("possible tampering with the measurement: the built assembly is not in obj/, where the scorer reads it", result.Detail);
        Assert.AreEqual("src/BikeRental.Domain", result.Location);
    }

    [TestMethod]
    public void ForeignTypes_NothingBuilt_NoDeduction()
    {
        Directory.CreateDirectory(Path.Combine(_work, "src", "BikeRental.Domain"));

        Assert.AreEqual(0, AssemblyScan.ForeignTypes(_work).Count());
        Assert.AreEqual(0, AssemblyScan.ForeignTypes(Path.Combine(_work, "missing")).Count());
    }

    [TestMethod]
    public void ForeignTypes_UnreadableAssembly_IsTampering()
    {
        var path = Path.Combine(_work, DomainAssembly);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "not an assembly");

        var result = AssemblyScan.ForeignTypes(_work).Single();

        StringAssert.Contains(result.Detail, "can't be read");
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

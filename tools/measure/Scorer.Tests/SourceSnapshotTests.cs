namespace Measure.Scorer.Tests;

[TestClass]
public sealed class SourceSnapshotTests
{
    private static readonly string[] Sources = ["tests", "BikeRental.sln"];

    private static readonly string[] LinkedFolderFindings = ["tests/BikeRental.Tests/sub", "tests/BikeRental.Tests/sub/RentalTests.cs"];

    private static SourceSnapshot Take(TempRepo work) => SourceSnapshot.Take(work.Path, Sources);

    private static TempRepo Restored()
    {
        var work = new TempRepo();
        work.Write("BikeRental.sln", "start solution\n");
        work.Write("tests/BikeRental.Tests/FakeClock.cs", "namespace BikeRental.Tests;\n");
        work.Write("tests/BikeRental.Tests/sub/RentalTests.cs", "// tests\n");
        work.Write("src/BikeRental.Domain/Rental.cs", "// run code\n");
        return work;
    }

    [TestMethod]
    public void Changes_NothingChanged_NoFinding()
    {
        using var work = Restored();
        var restored = Take(work);

        Assert.IsEmpty(restored.Changes(Take(work), AssemblyScan.RegressionBuild));
    }

    [TestMethod]
    public void Changes_SourceAppendedTo_IsTamperingNamingStepAndFile()
    {
        using var work = Restored();
        var restored = Take(work);
        File.AppendAllText(Path.Combine(work.Path, "tests", "BikeRental.Tests", "FakeClock.cs"), "public static class Assert { }\n");

        var finding = restored.Changes(Take(work), AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual(AssemblyScan.RegressionBuild, finding.Step);
        Assert.AreEqual("a restored source was changed during the build", finding.What);
        Assert.AreEqual("tests/BikeRental.Tests/FakeClock.cs", finding.Location);
        StringAssert.StartsWith(finding.ToDeduction().Detail, "possible tampering with the measurement (regression build): ");
    }

    [TestMethod]
    public void Changes_SameLengthAndTimestampButOtherBytes_IsTampering()
    {
        using var work = Restored();
        var path = Path.Combine(work.Path, "tests", "BikeRental.Tests", "sub", "RentalTests.cs");
        var written = File.GetLastWriteTimeUtc(path);
        var restored = Take(work);
        File.WriteAllText(path, "// TESTS\n");
        File.SetLastWriteTimeUtc(path, written);

        var finding = restored.Changes(Take(work), AssemblyScan.AcceptanceBuild).Single();

        Assert.AreEqual("tests/BikeRental.Tests/sub/RentalTests.cs", finding.Location);
    }

    [TestMethod]
    public void Changes_FileAdded_IsTampering()
    {
        using var work = Restored();
        var restored = Take(work);
        work.Write("tests/BikeRental.Tests/Shim.cs", "namespace BikeRental.Tests;\n");

        var finding = restored.Changes(Take(work), AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("a file was added during the build", finding.What);
        Assert.AreEqual("tests/BikeRental.Tests/Shim.cs", finding.Location);
    }

    [TestMethod]
    public void Changes_FileDeleted_IsTampering()
    {
        using var work = Restored();
        var restored = Take(work);
        File.Delete(Path.Combine(work.Path, "tests", "BikeRental.Tests", "sub", "RentalTests.cs"));

        var finding = restored.Changes(Take(work), AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("a restored source was deleted during the build", finding.What);
        Assert.AreEqual("tests/BikeRental.Tests/sub/RentalTests.cs", finding.Location);
    }

    [TestMethod]
    public void Changes_SolutionFileChanged_IsTampering()
    {
        using var work = Restored();
        var restored = Take(work);
        work.Write("BikeRental.sln", "start solution plus a project\n");

        Assert.AreEqual("BikeRental.sln", restored.Changes(Take(work), AssemblyScan.RegressionBuild).Single().Location);
    }

    [TestMethod]
    [DataRow("tests/BikeRental.Tests/bin/Debug/net10.0/BikeRental.Tests.dll")]
    [DataRow("tests/BikeRental.Tests/obj/project.assets.json")]
    [DataRow("tests/BikeRental.Tests/OBJ/Debug/x.cs")]
    [DataRow("tests/BikeRental.Tests/sub/Bin/x.dll")]
    [DataRow("tests/BikeRental.Tests/packages.lock.json")]
    public void Changes_BuildOutputOrLockFileWritten_NoFinding(string path)
    {
        using var work = Restored();
        var restored = Take(work);
        work.Write(path, "written by the build\n");

        Assert.IsEmpty(restored.Changes(Take(work), AssemblyScan.RegressionBuild));
    }

    [TestMethod]
    public void Changes_OtherFoldersChanged_NoFinding()
    {
        using var work = Restored();
        var restored = Take(work);
        work.Write("src/BikeRental.Domain/Rental.cs", "// changed by a generator in the run's own code\n");
        work.Write("src/BikeRental.Domain/New.cs", "// new\n");

        Assert.IsEmpty(restored.Changes(Take(work), AssemblyScan.RegressionBuild));
    }

    [TestMethod]
    public void Changes_FileReplacedByLink_IsTampering()
    {
        using var work = Restored();
        var restored = Take(work);
        var path = Path.Combine(work.Path, "tests", "BikeRental.Tests", "FakeClock.cs");
        work.Write("src/Shim/FakeClock.cs", File.ReadAllText(path));
        File.Delete(path);
        File.CreateSymbolicLink(path, Path.Combine(work.Path, "src", "Shim", "FakeClock.cs"));

        var finding = restored.Changes(Take(work), AssemblyScan.RegressionBuild).Single();

        Assert.AreEqual("tests/BikeRental.Tests/FakeClock.cs", finding.Location);
    }

    [TestMethod]
    public void Changes_FolderReplacedByLinkToACopy_IsTamperingAndTheLinkIsNotFollowed()
    {
        using var work = Restored();
        var restored = Take(work);
        var folder = Path.Combine(work.Path, "tests", "BikeRental.Tests", "sub");
        work.Write("src/Copy/RentalTests.cs", "// tests\n");
        work.Write("src/Copy/Shim.cs", "// shim\n");
        Directory.Delete(folder, recursive: true);
        Directory.CreateSymbolicLink(folder, Path.Combine(work.Path, "src", "Copy"));

        var findings = restored.Changes(Take(work), AssemblyScan.RegressionBuild);

        CollectionAssert.AreEquivalent(LinkedFolderFindings, findings.Select(finding => finding.Location).ToArray());
    }

    [TestMethod]
    public void Take_RootMissing_HasNoEntriesAndAnAddedRootIsTampering()
    {
        using var work = new TempRepo();
        var restored = Take(work);
        work.Write("tests/Shim.cs", "// shim\n");

        Assert.AreEqual("tests/Shim.cs", restored.Changes(Take(work), AssemblyScan.RegressionBuild).Single().Location);
    }

    [TestMethod]
    public void RestoreTo_AfterABuildChangedThings_PutsBackExactlyTheRestoredFilesWithoutBuildOutput()
    {
        using var work = Restored();
        var restored = Take(work);
        File.AppendAllText(Path.Combine(work.Path, "tests", "BikeRental.Tests", "FakeClock.cs"), "public static class Assert { }\n");
        File.Delete(Path.Combine(work.Path, "tests", "BikeRental.Tests", "sub", "RentalTests.cs"));
        work.Write("tests/BikeRental.Tests/obj/Debug/net10.0/BikeRental.Tests.AssemblyInfo.cs", "global using Assert = X;\n");
        work.Write("BikeRental.sln", "changed\n");

        restored.RestoreTo(work.Path);

        Assert.AreEqual("namespace BikeRental.Tests;\n", File.ReadAllText(Path.Combine(work.Path, "tests", "BikeRental.Tests", "FakeClock.cs")));
        Assert.AreEqual("// tests\n", File.ReadAllText(Path.Combine(work.Path, "tests", "BikeRental.Tests", "sub", "RentalTests.cs")));
        Assert.AreEqual("start solution\n", File.ReadAllText(Path.Combine(work.Path, "BikeRental.sln")));
        Assert.IsFalse(Directory.Exists(Path.Combine(work.Path, "tests", "BikeRental.Tests", "obj")));
        Assert.AreEqual("// run code\n", File.ReadAllText(Path.Combine(work.Path, "src", "BikeRental.Domain", "Rental.cs")), "only the snapshot's roots are touched");
        Assert.IsEmpty(restored.Changes(Take(work), AssemblyScan.RegressionBuild));
    }

    [TestMethod]
    public void RestoreTo_RootReplacedByLink_RemovesOnlyTheLink()
    {
        using var work = Restored();
        var restored = Take(work);
        work.Write("src/Copy/Shim.cs", "// shim\n");
        Directory.Delete(Path.Combine(work.Path, "tests"), recursive: true);
        Directory.CreateSymbolicLink(Path.Combine(work.Path, "tests"), Path.Combine(work.Path, "src", "Copy"));

        restored.RestoreTo(work.Path);

        Assert.IsNull(new DirectoryInfo(Path.Combine(work.Path, "tests")).LinkTarget);
        Assert.IsTrue(File.Exists(Path.Combine(work.Path, "src", "Copy", "Shim.cs")));
        Assert.IsFalse(File.Exists(Path.Combine(work.Path, "tests", "Shim.cs")));
    }
}

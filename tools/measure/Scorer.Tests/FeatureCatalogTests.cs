namespace Measure.Scorer.Tests;

[TestClass]
public sealed class FeatureCatalogTests
{
    [TestMethod]
    public void Parse_RepoFeaturesJson_ReadsAllSixFeatures()
    {
        var features = FeatureCatalog.Parse(File.ReadAllText(FindRepoFeaturesJson()));

        Assert.HasCount(6, features);
        var f2 = features.Single(f => f.Id == "F2");
        Assert.HasCount(7, f2.AcceptanceCriteria);
        string[] expectedPaths = ["src/BikeRental.Domain/", "tests/BikeRental.Tests/"];
        CollectionAssert.AreEqual(expectedPaths, f2.AllowedPaths.ToArray());
        Assert.IsFalse(f2.Passes);
    }

    [TestMethod]
    public void Find_UnknownId_ReturnsNull()
    {
        var json = File.ReadAllText(FindRepoFeaturesJson());

        Assert.IsNull(FeatureCatalog.Find(json, "F99"));
    }

    // Walks up from the test assembly until the folder holds both features.json and BikeRental.sln.
    private static string FindRepoFeaturesJson()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "features.json")) &&
                File.Exists(Path.Combine(dir.FullName, "BikeRental.sln")))
            {
                return Path.Combine(dir.FullName, "features.json");
            }
        }

        throw new InvalidOperationException("features.json next to BikeRental.sln not found above " + AppContext.BaseDirectory);
    }
}

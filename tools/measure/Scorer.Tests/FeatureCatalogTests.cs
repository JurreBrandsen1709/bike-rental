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

    [TestMethod]
    [DataRow("id")]
    [DataRow("acceptanceCriteria")]
    [DataRow("allowedPaths")]
    public void Parse_FeatureMissingField_ThrowsScorerExceptionNamingIt(string field)
    {
        var fields = new Dictionary<string, object>
        {
            ["id"] = "F2",
            ["title"] = "Late fee",
            ["acceptanceCriteria"] = new[] { "one" },
            ["allowedPaths"] = new[] { "src/" },
        };
        fields.Remove(field);
        var json = System.Text.Json.JsonSerializer.Serialize(new { features = new[] { fields } });

        var ex = Assert.ThrowsExactly<ScorerException>(() => FeatureCatalog.Parse(json));

        StringAssert.Contains(ex.Message, field);
    }

    [TestMethod]
    public void Parse_InvalidJson_ThrowsScorerException()
    {
        Assert.ThrowsExactly<ScorerException>(() => FeatureCatalog.Parse("{ not json"));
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

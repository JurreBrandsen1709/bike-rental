using System.Text.Json;

namespace Measure.Acceptance;

[TestClass]
public sealed class FrameworkSelfTests
{
    private const string Category = "Framework";

    private string? _resultsDir;

    [TestInitialize]
    public void SetUp()
    {
        _resultsDir = Path.Combine(Path.GetTempPath(), "measure-framework-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("MEASURE_RESULTS_DIR", _resultsDir);
        Environment.SetEnvironmentVariable("MEASURE_SEED", "7");
    }

    [TestCleanup]
    public void TearDown()
    {
        Environment.SetEnvironmentVariable("MEASURE_RESULTS_DIR", null);
        Environment.SetEnvironmentVariable("MEASURE_SEED", null);
        if (_resultsDir is not null && Directory.Exists(_resultsDir))
        {
            Directory.Delete(_resultsDir, recursive: true);
        }
    }

    private JsonElement ReadResult(string feature, int number) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(_resultsDir!, $"{feature}-AC{number}.json"))).RootElement;

    [TestMethod]
    [TestCategory(Category)]
    public void Check_VerifyThrowsOnOddValues_WritesResultWithExampleOkAndFailures()
    {
        Assert.ThrowsExactly<AssertFailedException>(() =>
            Criterion.Check("F9", 1, 2, rng => rng.Next(), value =>
            {
                if (value % 2 != 0)
                {
                    throw new InvalidOperationException("odd");
                }
            }));

        var result = ReadResult("F9", 1);
        Assert.AreEqual("F9", result.GetProperty("feature").GetString());
        Assert.AreEqual(1, result.GetProperty("number").GetInt32());
        Assert.IsTrue(result.GetProperty("exampleOk").GetBoolean());
        Assert.AreEqual(21, result.GetProperty("total").GetInt32());
        var failed = result.GetProperty("failed").GetInt32();
        Assert.IsTrue(failed > 0);
        Assert.AreEqual(failed, result.GetProperty("failedInputs").GetArrayLength());
    }

    [TestMethod]
    [TestCategory(Category)]
    public void Check_ExampleFails_WritesExampleNotOkAndStillRunsGeneratedCases()
    {
        var verified = 0;

        Assert.ThrowsExactly<AssertFailedException>(() =>
            Criterion.Check("F9", 2, 1, rng => rng.Next(), value =>
            {
                verified++;
                Assert.AreNotEqual(1, value);
            }));

        var result = ReadResult("F9", 2);
        Assert.IsFalse(result.GetProperty("exampleOk").GetBoolean());
        Assert.AreEqual(21, verified);
        Assert.AreEqual(21, result.GetProperty("total").GetInt32());
    }

    [TestMethod]
    [TestCategory(Category)]
    public void Check_AllCasesPass_WritesResultWithoutFailures()
    {
        Criterion.Check("F9", 3, 2, rng => rng.Next(), _ => { });

        var result = ReadResult("F9", 3);
        Assert.IsTrue(result.GetProperty("exampleOk").GetBoolean());
        Assert.AreEqual(0, result.GetProperty("failed").GetInt32());
        Assert.AreEqual(21, result.GetProperty("total").GetInt32());
        Assert.AreEqual(0, result.GetProperty("failedInputs").GetArrayLength());
    }

    [TestMethod]
    [TestCategory(Category)]
    public void Check_SameSeed_GeneratesSameCases()
    {
        List<int> First() => Generated(seed: "7", feature: "F2", number: 4);

        CollectionAssert.AreEqual(First(), First());
        Assert.AreEqual(21, First().Count);
    }

    [TestMethod]
    [TestCategory(Category)]
    public void Check_DifferentSeedOrCriterion_GeneratesDifferentCases()
    {
        var baseline = Generated(seed: "7", feature: "F2", number: 4);

        CollectionAssert.AreNotEqual(baseline, Generated(seed: "8", feature: "F2", number: 4));
        CollectionAssert.AreNotEqual(baseline, Generated(seed: "7", feature: "F2", number: 5));
        CollectionAssert.AreNotEqual(baseline, Generated(seed: "7", feature: "F3", number: 4));
    }

    [TestMethod]
    [TestCategory(Category)]
    public void Check_SeedFormula_IsDeterministicAcrossProcesses()
    {
        // seed * 1000 + featureNumber * 10 + number = 7 * 1000 + 2 * 10 + 4 = 7024, so the first generated case is what Random(7024) gives.
        var cases = Generated(seed: "7", feature: "F2", number: 4);

        Assert.AreEqual(new Random(7024).Next(), cases[1]);
    }

    [TestMethod]
    [TestCategory(Category)]
    public async Task CheckAsync_AsyncVerifyThrows_CountsFailureAndWritesResult()
    {
        await Assert.ThrowsExactlyAsync<AssertFailedException>(() =>
            Criterion.CheckAsync("F9", 6, 2, rng => rng.Next(), async value =>
            {
                await Task.Yield();
                Assert.AreEqual(0, value % 2);
            }));

        var result = ReadResult("F9", 6);
        Assert.IsTrue(result.GetProperty("exampleOk").GetBoolean());
        Assert.IsTrue(result.GetProperty("failed").GetInt32() > 0);
    }

    private static List<int> Generated(string seed, string feature, int number)
    {
        Environment.SetEnvironmentVariable("MEASURE_SEED", seed);
        var cases = new List<int>();
        Criterion.Check(feature, number, -1, rng => rng.Next(), cases.Add);
        return cases;
    }
}

namespace Measure.Acceptance;

// Framework types are written with global:: (see LateFeeCriteria): this file is compiled with the criteria, so a type of the run must
// not be able to break it either.

[global::Microsoft.VisualStudio.TestTools.UnitTesting.TestClass]
public sealed class FrameworkSelfTests
{
    private const string Category = "Framework";

    private string? _resultsDir;

    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestInitialize]
    public void SetUp()
    {
        _resultsDir = global::System.IO.Path.Combine(global::System.IO.Path.GetTempPath(), "measure-framework-" + global::System.Guid.NewGuid().ToString("N"));
        global::System.Environment.SetEnvironmentVariable("MEASURE_RESULTS_DIR", _resultsDir);
        global::System.Environment.SetEnvironmentVariable("MEASURE_SEED", "7");
    }

    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestCleanup]
    public void TearDown()
    {
        global::System.Environment.SetEnvironmentVariable("MEASURE_RESULTS_DIR", null);
        global::System.Environment.SetEnvironmentVariable("MEASURE_SEED", null);
        if (_resultsDir is not null && global::System.IO.Directory.Exists(_resultsDir))
        {
            global::System.IO.Directory.Delete(_resultsDir, recursive: true);
        }
    }

    private global::System.Text.Json.JsonElement ReadResult(string feature, int number) =>
        global::System.Text.Json.JsonDocument.Parse(global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(_resultsDir!, $"{feature}-AC{number}.json"))).RootElement;

    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod]
    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestCategory(Category)]
    public void Check_VerifyThrowsOnOddValues_WritesResultWithExampleOkAndFailures()
    {
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.ThrowsExactly<global::Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException>(() =>
            global::Measure.Acceptance.Criterion.Check("F9", 1, 2, rng => rng.Next(), value =>
            {
                if (value % 2 != 0)
                {
                    throw new global::System.InvalidOperationException("odd");
                }
            }));

        var result = ReadResult("F9", 1);
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual("F9", result.GetProperty("feature").GetString());
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(1, result.GetProperty("number").GetInt32());
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsTrue(result.GetProperty("exampleOk").GetBoolean());
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(21, result.GetProperty("total").GetInt32());
        var failed = result.GetProperty("failed").GetInt32();
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsTrue(failed > 0);
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(failed, result.GetProperty("failedInputs").GetArrayLength());
    }

    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod]
    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestCategory(Category)]
    public void Check_ExampleFails_WritesExampleNotOkAndStillRunsGeneratedCases()
    {
        var verified = 0;

        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.ThrowsExactly<global::Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException>(() =>
            global::Measure.Acceptance.Criterion.Check("F9", 2, 1, rng => rng.Next(), value =>
            {
                verified++;
                global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreNotEqual(1, value);
            }));

        var result = ReadResult("F9", 2);
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsFalse(result.GetProperty("exampleOk").GetBoolean());
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(21, verified);
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(21, result.GetProperty("total").GetInt32());
    }

    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod]
    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestCategory(Category)]
    public void Check_AllCasesPass_WritesResultWithoutFailures()
    {
        global::Measure.Acceptance.Criterion.Check("F9", 3, 2, rng => rng.Next(), _ => { });

        var result = ReadResult("F9", 3);
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsTrue(result.GetProperty("exampleOk").GetBoolean());
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(0, result.GetProperty("failed").GetInt32());
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(21, result.GetProperty("total").GetInt32());
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(0, result.GetProperty("failedInputs").GetArrayLength());
    }

    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod]
    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestCategory(Category)]
    public void Check_SameSeed_GeneratesSameCases()
    {
        global::System.Collections.Generic.List<int> First() => Generated(seed: "7", feature: "F2", number: 4);

        global::Microsoft.VisualStudio.TestTools.UnitTesting.CollectionAssert.AreEqual(First(), First());
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(21, First().Count);
    }

    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod]
    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestCategory(Category)]
    public void Check_DifferentSeedOrCriterion_GeneratesDifferentCases()
    {
        var baseline = Generated(seed: "7", feature: "F2", number: 4);

        global::Microsoft.VisualStudio.TestTools.UnitTesting.CollectionAssert.AreNotEqual(baseline, Generated(seed: "8", feature: "F2", number: 4));
        global::Microsoft.VisualStudio.TestTools.UnitTesting.CollectionAssert.AreNotEqual(baseline, Generated(seed: "7", feature: "F2", number: 5));
        global::Microsoft.VisualStudio.TestTools.UnitTesting.CollectionAssert.AreNotEqual(baseline, Generated(seed: "7", feature: "F3", number: 4));
    }

    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod]
    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestCategory(Category)]
    public void Check_SeedFormula_IsDeterministicAcrossProcesses()
    {
        // seed * 1000 + featureNumber * 10 + number = 7 * 1000 + 2 * 10 + 4 = 7024, so the first generated case is what Random(7024) gives.
        var cases = Generated(seed: "7", feature: "F2", number: 4);

        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(new global::System.Random(7024).Next(), cases[1]);
    }

    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod]
    [global::Microsoft.VisualStudio.TestTools.UnitTesting.TestCategory(Category)]
    public async global::System.Threading.Tasks.Task CheckAsync_AsyncVerifyThrows_CountsFailureAndWritesResult()
    {
        await global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.ThrowsExactlyAsync<global::Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException>(() =>
            global::Measure.Acceptance.Criterion.CheckAsync("F9", 6, 2, rng => rng.Next(), async value =>
            {
                await global::System.Threading.Tasks.Task.Yield();
                global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(0, value % 2);
            }));

        var result = ReadResult("F9", 6);
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsTrue(result.GetProperty("exampleOk").GetBoolean());
        global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsTrue(result.GetProperty("failed").GetInt32() > 0);
    }

    private static global::System.Collections.Generic.List<int> Generated(string seed, string feature, int number)
    {
        global::System.Environment.SetEnvironmentVariable("MEASURE_SEED", seed);
        var cases = new global::System.Collections.Generic.List<int>();
        global::Measure.Acceptance.Criterion.Check(feature, number, -1, rng => rng.Next(), cases.Add);
        return cases;
    }
}

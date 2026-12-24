namespace Measure.Scorer.Tests;

[TestClass]
public sealed class OutputParsersTests
{
    private static readonly string[] ExpectedCompileError =
    [
        "/work/tests/BikeRental.Tests/MoneyTests.cs(11,41): error CS0117: 'Money' does not contain a definition for 'RoundToCentz'",
    ];

    private static readonly string[] ExpectedFailedTest = ["RoundToCents_HalfCentAmounts_RoundsHalfAwayFromZero"];
    private static readonly string[] ExpectedSingleLineFailures = ["ParamTest (\"a\")", "OtherTest"];

    [TestMethod]
    public void Warnings_BuildLogWithThreeWarnings_ReturnsThree()
    {
        Assert.AreEqual(3, OutputParsers.Warnings(SampleLogs.BuildThreeWarnings));
    }

    [TestMethod]
    public void Warnings_CleanBuild_ReturnsZero()
    {
        Assert.AreEqual(0, OutputParsers.Warnings(SampleLogs.BuildClean));
    }

    [TestMethod]
    public void Warnings_NoCountLine_ReturnsNull()
    {
        Assert.IsNull(OutputParsers.Warnings("MSBUILD : error MSB1009: Project file does not exist."));
    }

    [TestMethod]
    public void Warnings_MoreThanOneCountLine_UsesTheLast()
    {
        Assert.AreEqual(5, OutputParsers.Warnings("    2 Warning(s)\n    0 Error(s)\n    5 Warning(s)\n    0 Error(s)\n"));
    }

    [TestMethod]
    public void CompileErrors_BuildLogWithOneError_ReturnsItOnceWithoutProjectSuffix()
    {
        CollectionAssert.AreEqual(ExpectedCompileError, OutputParsers.CompileErrors(SampleLogs.BuildCompileError).ToList());
    }

    [TestMethod]
    public void CompileErrors_CleanBuild_ReturnsNothing()
    {
        Assert.AreEqual(0, OutputParsers.CompileErrors(SampleLogs.BuildClean).Count);
    }

    [TestMethod]
    public void TestSummary_AllPassed_ReturnsCounts()
    {
        var summary = OutputParsers.TestSummary(SampleLogs.TestAllPassed);

        Assert.IsNotNull(summary);
        Assert.AreEqual(23, summary.Passed);
        Assert.AreEqual(0, summary.Failed);
        Assert.AreEqual(23, summary.Total);
        Assert.AreEqual(0, summary.FailedTests.Count);
    }

    [TestMethod]
    public void TestSummary_OneFailed_ReturnsCountsAndNameWithoutDuration()
    {
        var summary = OutputParsers.TestSummary(SampleLogs.TestOneFailed);

        Assert.IsNotNull(summary);
        Assert.AreEqual(22, summary.Passed);
        Assert.AreEqual(1, summary.Failed);
        Assert.AreEqual(23, summary.Total);
        CollectionAssert.AreEqual(ExpectedFailedTest, summary.FailedTests.ToList());
    }

    [TestMethod]
    public void TestSummary_TwoAssemblies_SumsBothLines()
    {
        var summary = OutputParsers.TestSummary(SampleLogs.TestAllPassed + "\n" + SampleLogs.TestOneFailed);

        Assert.IsNotNull(summary);
        Assert.AreEqual(45, summary.Passed);
        Assert.AreEqual(1, summary.Failed);
        Assert.AreEqual(46, summary.Total);
        Assert.AreEqual(1, summary.FailedTests.Count);
    }

    [TestMethod]
    public void TestSummary_SingleLineFormat_SumsAllLines()
    {
        const string log = """
              Failed ParamTest ("a") [3 ms]
              Failed OtherTest [1 ms]
            Failed!  - Failed:     2, Passed:    10, Skipped:     1, Total:    13, Duration: 5 s - A.dll (net10.0)
            Passed!  - Failed:     0, Passed:     4, Skipped:     0, Total:     4, Duration: 1 s - B.dll (net10.0)
            """;

        var summary = OutputParsers.TestSummary(log);

        Assert.IsNotNull(summary);
        Assert.AreEqual(14, summary.Passed);
        Assert.AreEqual(2, summary.Failed);
        Assert.AreEqual(17, summary.Total);
        CollectionAssert.AreEqual(ExpectedSingleLineFailures, summary.FailedTests.ToList());
    }

    [TestMethod]
    public void TestSummary_NoSummaryLine_ReturnsNull()
    {
        Assert.IsNull(OutputParsers.TestSummary("The test source file \"/work/tests/BikeRental.Tests/bin/Debug/net10.0/BikeRental.Tests.dll\" provided was not found."));
    }
}

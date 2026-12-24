namespace Measure.Scorer.Tests;

[TestClass]
public sealed class DotnetStepsTests
{
    private static readonly string[] ExpectedFailedTest = ["RoundToCents_HalfCentAmounts_RoundsHalfAwayFromZero"];

    private static readonly string[] ExpectedOnlyA = ["tests/A.cs"];

    private const string BaseTest = "namespace T;\npublic class A { }\n";

    private static ProcessResult Ok(string stdout) => new(0, stdout, stdout);

    private static ProcessResult Failed(string stdout) => new(1, stdout, stdout);

    private static bool IsBuild(RecordedCall call) => call.Args[0] == "build";

    [TestMethod]
    public void Build_CleanBuild_RunsDotnetBuildWithStableFlagsInWorkDir()
    {
        var runner = new FakeProcessRunner(Ok(SampleLogs.BuildClean));

        var result = new DotnetSteps(runner).Build("/work dir");

        Assert.IsTrue(result.Ok);
        Assert.AreEqual(0, result.Warnings);
        Assert.AreEqual(0, result.Errors.Count);
        var call = runner.Calls.Single();
        Assert.AreEqual("/work dir", call.WorkingDirectory);
        Assert.AreEqual("dotnet build BikeRental.sln --no-incremental -p:TreatWarningsAsErrors=false -tl:off -nologo", call.CommandLine);
    }

    [TestMethod]
    public void Build_WarningsInLog_ReturnsWarningCount()
    {
        var result = new DotnetSteps(new FakeProcessRunner(Ok(SampleLogs.BuildThreeWarnings))).Build("/work");

        Assert.IsTrue(result.Ok);
        Assert.AreEqual(3, result.Warnings);
    }

    [TestMethod]
    public void Build_CompileError_ReturnsNotOkWithErrors()
    {
        var result = new DotnetSteps(new FakeProcessRunner(Failed(SampleLogs.BuildCompileError))).Build("/work");

        Assert.IsFalse(result.Ok);
        Assert.AreEqual(1, result.Errors.Count);
        StringAssert.Contains(result.Errors[0], "error CS0117");
    }

    [TestMethod]
    public void Build_FailsWithoutErrorLines_ReportsExitCode()
    {
        var result = new DotnetSteps(new FakeProcessRunner(new ProcessResult(145, "Unexpected\n", "Unexpected\n"))).Build("/work");

        Assert.IsFalse(result.Ok);
        StringAssert.Contains(result.Errors.Single(), "145");
    }

    [TestMethod]
    public void Test_OneFailingTest_RunsDotnetTestWithoutBuildAndReturnsSummary()
    {
        var runner = new FakeProcessRunner(Failed(SampleLogs.TestOneFailed));

        var summary = new DotnetSteps(runner).Test("/work dir");

        Assert.IsNotNull(summary);
        Assert.AreEqual(1, summary.Failed);
        var call = runner.Calls.Single();
        Assert.AreEqual("/work dir", call.WorkingDirectory);
        Assert.AreEqual("dotnet test BikeRental.sln --no-build -tl:off -nologo --logger console;verbosity=normal", call.CommandLine);
        Assert.AreEqual("console;verbosity=normal", call.Args[^1]);
        Assert.AreEqual("--logger", call.Args[^2]);
    }

    [TestMethod]
    public void Test_NoSummaryInOutput_ReturnsNull()
    {
        Assert.IsNull(new DotnetSteps(new FakeProcessRunner(Failed("nothing useful"))).Test("/work"));
    }

    [TestMethod]
    public void Regression_RunDeletedBaseTestFile_RestoresItBeforeBuilding()
    {
        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        repo.Write("tests/sub dir/B.cs", "// b\n");
        var start = repo.Commit("base");
        using var work = new TempRepo();
        work.Write("src/Keep.cs", "// student code\n");
        var existedDuringBuild = false;
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                existedDuringBuild = File.Exists(Path.Combine(work.Path, "tests", "A.cs"));
                return Ok(SampleLogs.BuildClean);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsTrue(existedDuringBuild);
        Assert.AreEqual(BaseTest, File.ReadAllText(Path.Combine(work.Path, "tests", "A.cs")));
        Assert.IsTrue(File.Exists(Path.Combine(work.Path, "tests", "sub dir", "B.cs")));
        Assert.IsTrue(File.Exists(Path.Combine(work.Path, "src", "Keep.cs")));
        Assert.AreEqual(2, runner.Calls.Count);
        Assert.AreEqual("build", runner.Calls[0].Args[0]);
        Assert.AreEqual("test", runner.Calls[1].Args[0]);
        Assert.IsTrue(runner.Calls.All(call => call.WorkingDirectory == work.Path));
        Assert.IsTrue(result.Compiles);
        Assert.IsTrue(result.Completed);
        Assert.AreEqual(0, result.FailedTests.Count);
    }

    [TestMethod]
    public void Regression_RunWeakenedBaseTest_OverwritesItWithBaseContent()
    {
        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        work.Write("tests/A.cs", "// assertions removed\n");
        var runner = new FakeProcessRunner(Ok(SampleLogs.BuildClean));

        new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.AreEqual(BaseTest, File.ReadAllText(Path.Combine(work.Path, "tests", "A.cs")));
    }

    [TestMethod]
    public void Regression_BuildFails_ReturnsNotCompilingWithErrors()
    {
        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(Failed(SampleLogs.BuildCompileError));

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsFalse(result.Compiles);
        Assert.IsFalse(result.Completed);
        Assert.AreEqual(1, result.CompileErrors.Count);
        Assert.AreEqual(0, result.FailedTests.Count);
        Assert.AreEqual(1, runner.Calls.Count, "tests must not run when the build fails");
    }

    [TestMethod]
    public void Regression_TestFails_ReturnsFailedTestNames()
    {
        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(call => IsBuild(call) ? Ok(SampleLogs.BuildClean) : Failed(SampleLogs.TestOneFailed));

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsTrue(result.Compiles);
        Assert.IsTrue(result.Completed);
        CollectionAssert.AreEqual(ExpectedFailedTest, result.FailedTests.ToList());
    }

    [TestMethod]
    public void Regression_TestRunPrintsNoSummary_ReturnsNotCompleted()
    {
        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(call => IsBuild(call) ? Ok(SampleLogs.BuildClean) : Failed("Test host process crashed"));

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsTrue(result.Compiles);
        Assert.IsFalse(result.Completed);
        Assert.AreEqual(0, result.FailedTests.Count);
    }

    [TestMethod]
    public void Regression_RunRenamedBaseTestFile_RemovesRenamedCopyAndRestoresOriginal()
    {
        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        work.Write("tests/Sub/Renamed.cs", BaseTest);
        var filesDuringBuild = new List<string>();
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                filesDuringBuild.AddRange(Directory.EnumerateFiles(Path.Combine(work.Path, "tests"), "*", SearchOption.AllDirectories)
                    .Select(file => Path.GetRelativePath(work.Path, file).Replace('\\', '/')));
                return Ok(SampleLogs.BuildClean);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        CollectionAssert.AreEqual(ExpectedOnlyA, filesDuringBuild);
        Assert.AreEqual(BaseTest, File.ReadAllText(Path.Combine(work.Path, "tests", "A.cs")));
    }

    [TestMethod]
    public void Regression_RunAddedTestFile_IsNotPartOfRegression()
    {
        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        work.Write("tests/A.cs", BaseTest);
        work.Write("tests/NewFailingTests.cs", "// added by the run\n");
        work.Write("src/Keep.cs", "// student code\n");
        var addedFileExistedDuringBuild = true;
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                addedFileExistedDuringBuild = File.Exists(Path.Combine(work.Path, "tests", "NewFailingTests.cs"));
            }

            return IsBuild(call) ? Ok(SampleLogs.BuildClean) : Ok(SampleLogs.TestAllPassed);
        });

        new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsFalse(addedFileExistedDuringBuild);
        Assert.IsTrue(File.Exists(Path.Combine(work.Path, "src", "Keep.cs")), "only tests/ is replaced");
    }

    [TestMethod]
    public void Regression_FailedCountWithoutNamedTests_ReturnsNotCompleted()
    {
        var result = RegressionWith(Failed("Total tests: 3\n     Passed: 2\n     Failed: 1\n"));

        Assert.IsTrue(result.Compiles);
        Assert.IsFalse(result.Completed);
    }

    [TestMethod]
    public void Regression_NonZeroExitWithoutFailedTests_ReturnsNotCompleted()
    {
        var result = RegressionWith(Failed(SampleLogs.TestAllPassed));

        Assert.IsTrue(result.Compiles);
        Assert.IsFalse(result.Completed);
    }

    [TestMethod]
    public void Regression_FailedTestsAreNamed_ReturnsCompleted()
    {
        var result = RegressionWith(Failed(SampleLogs.TestOneFailed));

        Assert.IsTrue(result.Completed);
        Assert.AreEqual(1, result.FailedTests.Count);
    }

    [TestMethod]
    public void BuildAndTest_AnyCall_AsksDotnetForEnglishOutput()
    {
        var runner = new FakeProcessRunner(Ok(SampleLogs.TestAllPassed));
        var steps = new DotnetSteps(runner);

        steps.Build("/work");
        steps.Test("/work");

        Assert.AreEqual(2, runner.Calls.Count);
        foreach (var call in runner.Calls)
        {
            Assert.IsNotNull(call.Env);
            Assert.AreEqual("en", call.Env["DOTNET_CLI_UI_LANGUAGE"]);
            Assert.AreEqual("1033", call.Env["VSLANG"]);
        }
    }

    private static RegressionResult RegressionWith(ProcessResult testResult)
    {
        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(call => IsBuild(call) ? Ok(SampleLogs.BuildClean) : testResult);

        return new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);
    }
}

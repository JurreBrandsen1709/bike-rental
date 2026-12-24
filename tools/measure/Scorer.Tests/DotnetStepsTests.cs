namespace Measure.Scorer.Tests;

[TestClass]
public sealed class DotnetStepsTests
{
    private static readonly string[] ExpectedFailedTest = ["RoundToCents_HalfCentAmounts_RoundsHalfAwayFromZero"];

    private static readonly string[] ExpectedOnlyA = ["tests/A.cs"];

    private static readonly string[] ExpectedFailedInputs = ["a", "b"];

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
        Assert.AreEqual("dotnet build BikeRental.sln --no-incremental -p:TreatWarningsAsErrors=false -tl:off -nologo -nodeReuse:false --disable-build-servers -noAutoResponse", call.CommandLine);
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
    public void Test_OneFailingTest_BuildsAndRunsDotnetTestAndReturnsSummary()
    {
        var runner = new FakeProcessRunner(Failed(SampleLogs.TestOneFailed));

        var summary = new DotnetSteps(runner).Test("/work dir");

        Assert.IsNotNull(summary);
        Assert.AreEqual(1, summary.Failed);
        var call = runner.Calls.Single();
        Assert.AreEqual("/work dir", call.WorkingDirectory);
        Assert.AreEqual("dotnet test BikeRental.sln -p:TreatWarningsAsErrors=false -tl:off -nologo --logger console;verbosity=normal --blame-hang-timeout 2m -nodeReuse:false --disable-build-servers -noAutoResponse", call.CommandLine);
        var logger = call.Args.ToList().IndexOf("--logger");
        Assert.AreEqual("console;verbosity=normal", call.Args[logger + 1], "the logger and its value are separate arguments");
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
    public void Regression_RunChangedSolution_BuildsWithStartSolution()
    {
        using var repo = new TempRepo();
        repo.Write("BikeRental.sln", "start solution\n");
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        work.Write("BikeRental.sln", "run's solution with tests/New/New.csproj\n");
        string? solutionDuringBuild = null;
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                solutionDuringBuild = File.ReadAllText(Path.Combine(work.Path, "BikeRental.sln"));
                return Ok(SampleLogs.BuildClean);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.AreEqual("start solution\n", solutionDuringBuild);
    }

    [TestMethod]
    public void Regression_RunDeletedSolution_RestoresStartSolution()
    {
        using var repo = new TempRepo();
        repo.Write("BikeRental.sln", "start solution\n");
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(call => Ok(IsBuild(call) ? SampleLogs.BuildClean : SampleLogs.TestAllPassed));

        new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.AreEqual("start solution\n", File.ReadAllText(Path.Combine(work.Path, "BikeRental.sln")));
    }

    [TestMethod]
    public void Regression_TestsFolderLockedByRun_ThrowsScorerException()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Uses Unix permissions to make a folder undeletable.");
            return;
        }

        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var locked = Path.Combine(work.Path, "tests", "locked");
        Directory.CreateDirectory(locked);
        File.WriteAllText(Path.Combine(locked, "Added.cs"), "// added by the run\n");
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var ex = Assert.ThrowsExactly<ScorerException>(() =>
                new DotnetSteps(new FakeProcessRunner(Ok(SampleLogs.BuildClean))).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start));

            StringAssert.StartsWith(ex.Message, "the run modified the work folder so it can't be prepared: ");
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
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

    [TestMethod]
    public void RunAcceptance_ResultFilesWritten_RunsFeatureFilterWithSeedAndResultsDirAndReadsThem()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(_ =>
        {
            results.Write("F2-AC1.json", """{"feature":"F2","number":1,"exampleOk":true,"failed":0,"total":21,"failedInputs":[]}""");
            results.Write("F2-AC2.json", """{"feature":"F2","number":2,"exampleOk":true,"failed":2,"total":21,"failedInputs":["a","b"]}""");
            return Failed("some tests failed");
        });

        var read = new DotnetSteps(runner).RunAcceptance("/work dir", "F2", seed: 42, results.Path);

        var call = runner.Calls.Single();
        Assert.AreEqual("/work dir", call.WorkingDirectory);
        Assert.AreEqual("dotnet test tools/measure/Acceptance --filter TestCategory=F2 -p:TreatWarningsAsErrors=false -tl:off -nologo --blame-hang-timeout 2m -nodeReuse:false --disable-build-servers -noAutoResponse", call.CommandLine);
        Assert.AreEqual("42", call.Env!["MEASURE_SEED"]);
        Assert.AreEqual(results.Path, call.Env["MEASURE_RESULTS_DIR"]);
        Assert.AreEqual("en", call.Env["DOTNET_CLI_UI_LANGUAGE"]);
        Assert.AreEqual("1033", call.Env["VSLANG"]);
        Assert.AreEqual(2, read.Count);
        Assert.IsTrue(read[0].ExampleOk);
        Assert.AreEqual(0, read[0].Failed);
        Assert.AreEqual(2, read[1].Failed);
        CollectionAssert.AreEqual(ExpectedFailedInputs, read[1].FailedInputs.ToArray());
    }

    [TestMethod]
    public void RunAcceptance_ExpectedCriterionHasNoResultFile_CountsItAsExampleFailed()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(_ =>
        {
            results.Write("F2-AC1.json", """{"feature":"F2","number":1,"exampleOk":true,"failed":0,"total":21,"failedInputs":[]}""");
            return Failed("build failed halfway");
        });

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path, expectedNumbers: [1, 2]);

        Assert.AreEqual(2, read.Count);
        Assert.IsTrue(read[0].ExampleOk);
        Assert.AreEqual(2, read[1].Number);
        Assert.IsFalse(read[1].ExampleOk);
        Assert.AreEqual(0, ScoreCalculator.PointsFor(read[1]));
    }

    [TestMethod]
    public void RunAcceptance_StaleResultFromEarlierRun_IsNotRead()
    {
        using var results = new TempRepo();
        results.Write("F2-AC1.json", """{"feature":"F2","number":1,"exampleOk":true,"failed":0,"total":21,"failedInputs":[]}""");
        var runner = new FakeProcessRunner(Failed("crash"));

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path, expectedNumbers: [1]);

        Assert.IsFalse(read.Single().ExampleOk);
    }

    [TestMethod]
    public void RunAcceptance_OtherFeatureResultsInFolder_AreIgnored()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(_ =>
        {
            results.Write("F3-AC1.json", """{"feature":"F3","number":1,"exampleOk":true,"failed":0,"total":21,"failedInputs":[]}""");
            return Ok("done");
        });

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path);

        Assert.AreEqual(0, read.Count);
    }

    [TestMethod]
    public void RunAcceptance_ResultFileIsNotJson_CountsAsMissing()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(_ =>
        {
            results.Write("F2-AC1.json", "{ not json");
            return Failed("crash");
        });

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path, expectedNumbers: [1]);

        Assert.IsFalse(read.Single().ExampleOk);
    }

    [TestMethod]
    public void RunAcceptance_ProcessKilledAfterTimeout_SurfacesAsMissingResults()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(new ProcessResult(-1, "timed out after 15 minutes", string.Empty));

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path, expectedNumbers: [1, 2]);

        Assert.AreEqual(2, read.Count);
        Assert.IsTrue(read.All(result => !result.ExampleOk));
    }

    [TestMethod]
    public void TestRuns_AllThreeKinds_PassBlameHangTimeoutOfTwoMinutes()
    {
        using var repo = new TempRepo();
        repo.Write("tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(call => IsBuild(call) ? Ok(SampleLogs.BuildClean) : Ok(SampleLogs.TestAllPassed));
        var steps = new DotnetSteps(runner);

        steps.Test(work.Path);
        steps.Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);
        steps.RunAcceptance(work.Path, "F2", 0, results.Path);

        var testCalls = runner.Calls.Where(call => !IsBuild(call)).ToList();
        Assert.AreEqual(3, testCalls.Count);
        foreach (var call in testCalls)
        {
            var index = call.Args.ToList().IndexOf("--blame-hang-timeout");
            Assert.IsTrue(index >= 0, call.CommandLine);
            Assert.AreEqual("2m", call.Args[index + 1]);
        }
    }
}

namespace Measure.Scorer.Tests;

[TestClass]
public sealed class DotnetStepsTests
{
    private static readonly string[] ExpectedFailedTest = ["RoundToCents_HalfCentAmounts_RoundsHalfAwayFromZero"];

    private static readonly string[] ExpectedOnlyA = ["tests/A.cs"];

    private static readonly string[] ExpectedFailedInputs = ["a", "b"];

    private static readonly string[] RegressionTamperedFiles = ["BikeRental.sln", "Directory.Build.props", "tests/BikeRental.Tests/Shim.cs"];

    private static readonly string[] OnlyFakeClock = ["FakeClock.cs"];

    private static readonly string[] ExpectedRegressionCalls =
        ["build BikeRental.sln --no-incremental", "build tests/BikeRental.Tests/BikeRental.Tests.csproj --no-dependencies", "test BikeRental.sln --no-build"];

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
    public void RunAcceptance_ResultFilesWritten_BuildsThenRunsFeatureFilterWithSeedAndResultsDirAndReadsThem()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                return Ok(SampleLogs.BuildClean);
            }

            results.Write("F2-AC1.json", """{"feature":"F2","number":1,"exampleOk":true,"failed":0,"total":21,"failedInputs":[]}""");
            results.Write("F2-AC2.json", """{"feature":"F2","number":2,"exampleOk":true,"failed":2,"total":21,"failedInputs":["a","b"]}""");
            return Failed("some tests failed");
        });

        var read = new DotnetSteps(runner).RunAcceptance("/work dir", "F2", seed: 42, results.Path).Results;

        Assert.HasCount(3, runner.Calls);
        var build = runner.Calls[0];
        Assert.AreEqual("/work dir", build.WorkingDirectory);
        Assert.AreEqual("dotnet build tools/measure/Acceptance -p:TreatWarningsAsErrors=false -tl:off -nologo -nodeReuse:false --disable-build-servers -noAutoResponse", build.CommandLine);
        Assert.IsFalse(build.Env!.ContainsKey("MEASURE_SEED"), "the build needs no seed");
        Assert.AreEqual("dotnet build tools/measure/Acceptance --no-dependencies -p:TreatWarningsAsErrors=false -tl:off -nologo -nodeReuse:false --disable-build-servers -noAutoResponse", runner.Calls[1].CommandLine);
        var call = runner.Calls[2];
        Assert.AreEqual("/work dir", call.WorkingDirectory);
        Assert.AreEqual("dotnet test tools/measure/Acceptance --no-build --filter TestCategory=F2 -tl:off -nologo --blame-hang-timeout 2m -nodeReuse:false --disable-build-servers -noAutoResponse", call.CommandLine);
        Assert.AreEqual("42", call.Env!["MEASURE_SEED"]);
        Assert.AreEqual(results.Path, call.Env["MEASURE_RESULTS_DIR"]);
        Assert.AreEqual("en", call.Env["DOTNET_CLI_UI_LANGUAGE"]);
        Assert.AreEqual("1033", call.Env["VSLANG"]);
        Assert.HasCount(2, read);
        Assert.IsTrue(read[0].ExampleOk);
        Assert.AreEqual(0, read[0].Failed);
        Assert.AreEqual(2, read[1].Failed);
        CollectionAssert.AreEqual(ExpectedFailedInputs, read[1].FailedInputs.ToArray());
    }

    [TestMethod]
    public void RunAcceptance_BuildFails_RunsNoTestsAndCountsEveryExpectedCriterionAsExampleFailed()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(Failed("error CS1002: ; expected"));

        var run = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path, expectedNumbers: [1, 2]);

        Assert.AreEqual("build", runner.Calls.Single().Args[0]);
        Assert.HasCount(2, run.Results);
        Assert.IsTrue(run.Results.All(result => !result.ExampleOk));
        Assert.IsEmpty(run.Tampering, "nothing was built, so nothing is loaded");
    }

    [TestMethod]
    public void RunAcceptance_BuiltClean_NoTampering()
    {
        using var work = new TempRepo();
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                BuildOutput.WriteAcceptance(work.Path);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        var run = new DotnetSteps(runner).RunAcceptance(work.Path, "F2", 0, results.Path);

        Assert.IsEmpty(run.Tampering);
    }

    [TestMethod]
    public void RunAcceptance_LoadedProjectDeclaresShim_ScansBeforeTheTestsRun()
    {
        using var work = new TempRepo();
        using var results = new TempRepo();
        const string domain = "../../../src/BikeRental.Domain/BikeRental.Domain.csproj";
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                BuildOutput.Write(work.Path, "tools/measure/Acceptance/Acceptance.csproj", new LoadedProject("BikeRental.Domain", domain, ("Measure.Acceptance", "Assert")));
            }
            else
            {
                // The run's code executes in the tests and puts a clean assembly back.
                BuildOutput.WriteAcceptance(work.Path);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        var finding = new DotnetSteps(runner).RunAcceptance(work.Path, "F2", 0, results.Path).Tampering.Single();

        Assert.AreEqual(AssemblyScan.AcceptanceBuild, finding.Step);
        Assert.AreEqual("BikeRental.Domain.dll declares type Measure.Acceptance.Assert outside the BikeRental namespaces", finding.What);
        Assert.AreEqual("src/BikeRental.Domain", finding.Location);
    }

    [TestMethod]
    public void RunAcceptance_ExpectedCriterionHasNoResultFile_CountsItAsExampleFailed()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                return Ok(SampleLogs.BuildClean);
            }

            results.Write("F2-AC1.json", """{"feature":"F2","number":1,"exampleOk":true,"failed":0,"total":21,"failedInputs":[]}""");
            return Failed("crashed halfway");
        });

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path, expectedNumbers: [1, 2]).Results;

        Assert.HasCount(2, read);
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
        var runner = new FakeProcessRunner(call => IsBuild(call) ? Ok(SampleLogs.BuildClean) : Failed("crash"));

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path, expectedNumbers: [1]).Results;

        Assert.IsFalse(read.Single().ExampleOk);
    }

    [TestMethod]
    public void RunAcceptance_OtherFeatureResultsInFolder_AreIgnored()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(call =>
        {
            if (!IsBuild(call))
            {
                results.Write("F3-AC1.json", """{"feature":"F3","number":1,"exampleOk":true,"failed":0,"total":21,"failedInputs":[]}""");
            }

            return Ok("done");
        });

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path).Results;

        Assert.IsEmpty(read);
    }

    [TestMethod]
    public void RunAcceptance_ResultFileIsNotJson_CountsAsMissing()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(call =>
        {
            if (!IsBuild(call))
            {
                results.Write("F2-AC1.json", "{ not json");
            }

            return IsBuild(call) ? Ok(SampleLogs.BuildClean) : Failed("crash");
        });

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path, expectedNumbers: [1]).Results;

        Assert.IsFalse(read.Single().ExampleOk);
    }

    [TestMethod]
    public void RunAcceptance_ProcessKilledAfterTimeout_SurfacesAsMissingResults()
    {
        using var results = new TempRepo();
        var runner = new FakeProcessRunner(call => IsBuild(call) ? Ok(SampleLogs.BuildClean) : new ProcessResult(-1, "timed out after 15 minutes", string.Empty));

        var read = new DotnetSteps(runner).RunAcceptance("/work", "F2", 0, results.Path, expectedNumbers: [1, 2]).Results;

        Assert.HasCount(2, read);
        Assert.IsTrue(read.All(result => !result.ExampleOk));
    }

    [TestMethod]
    public void Regression_BaseTestProjectLoadsShim_ScansBeforeTheTestsRun()
    {
        using var repo = new TempRepo();
        repo.Write("tests/BikeRental.Tests/BikeRental.Tests.csproj", "<Project />\n");
        repo.Write("tests/BikeRental.Tests/A.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        const string domain = "../../src/BikeRental.Domain/BikeRental.Domain.csproj";
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                BuildOutput.Write(work.Path, "tests/BikeRental.Tests/BikeRental.Tests.csproj", new LoadedProject("BikeRental.Domain", domain, ("BikeRental.Tests", "Assert")));
                return Ok(SampleLogs.BuildClean);
            }

            BuildOutput.WriteBaseTests(work.Path); // the run's code puts a clean assembly back while the tests run
            return Ok(SampleLogs.TestAllPassed);
        });

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        var finding = result.Tampering!.Single();
        Assert.AreEqual(AssemblyScan.RegressionBuild, finding.Step);
        Assert.AreEqual("BikeRental.Domain.dll declares type BikeRental.Tests.Assert in a namespace of the base tests", finding.What);
        Assert.IsTrue(result.Completed);
    }

    [TestMethod]
    public void Regression_BaseTestProjectBuiltClean_NoTampering()
    {
        using var repo = new TempRepo();
        repo.Write("tests/BikeRental.Tests/BikeRental.Tests.csproj", "<Project />\n");
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                BuildOutput.WriteBaseTests(work.Path);
                return Ok(SampleLogs.BuildClean);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsEmpty(result.Tampering!);
    }

    [TestMethod]
    public void Regression_BuildFails_ScansNothing()
    {
        using var repo = new TempRepo();
        repo.Write("tests/BikeRental.Tests/BikeRental.Tests.csproj", "<Project />\n");
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(Failed("error CS1002: ; expected"));

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsFalse(result.Compiles);
        Assert.IsTrue(result.Tampering is null || result.Tampering.Count == 0);
    }

    // R59: code of the run's that executes during a test build (a source generator, say) must not change what the tests compile.
    [TestMethod]
    public void Regression_BuildAppendsToABaseTestSource_IsTamperingNamingRegressionBuildAndFile()
    {
        using var repo = new TempRepo();
        repo.Write("tests/BikeRental.Tests/BikeRental.Tests.csproj", "<Project />\n");
        repo.Write("tests/BikeRental.Tests/FakeClock.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                File.AppendAllText(Path.Combine(work.Path, "tests", "BikeRental.Tests", "FakeClock.cs"), "public static class Assert { }\n");
                BuildOutput.WriteBaseTests(work.Path);
                return Ok(SampleLogs.BuildClean);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        var finding = result.Tampering!.Single();
        Assert.AreEqual(AssemblyScan.RegressionBuild, finding.Step);
        Assert.AreEqual("a restored source was changed during the build", finding.What);
        Assert.AreEqual("tests/BikeRental.Tests/FakeClock.cs", finding.Location);
    }

    // The second source check runs before the tests, as Acceptance's does: a file written during a test run is not a build's doing.
    [TestMethod]
    public void Regression_TestRunWritesIntoTests_IsNotCheckedAgainstTheBuild()
    {
        using var repo = new TempRepo();
        repo.Write("tests/BikeRental.Tests/BikeRental.Tests.csproj", "<Project />\n");
        repo.Write("tests/BikeRental.Tests/FakeClock.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                BuildOutput.WriteBaseTests(work.Path);
                return Ok(SampleLogs.BuildClean);
            }

            File.AppendAllText(Path.Combine(work.Path, "tests", "BikeRental.Tests", "FakeClock.cs"), "// written by a test\n");
            return Ok(SampleLogs.TestAllPassed);
        });

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsEmpty(result.Tampering!);
    }

    [TestMethod]
    public void Regression_BuildAddsASourceAndChangesTheSolutionAndARootBuildFile_IsTamperingForEach()
    {
        using var repo = new TempRepo();
        repo.Write("BikeRental.sln", "start solution\n");
        repo.Write("tests/BikeRental.Tests/BikeRental.Tests.csproj", "<Project />\n");
        var start = repo.Commit("base");
        using var work = new TempRepo();
        work.Write("Directory.Build.props", "<Project />\n");
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                work.Write("tests/BikeRental.Tests/Shim.cs", "// shim\n");
                work.Write("BikeRental.sln", "start solution plus a project\n");
                work.Write("Directory.Build.props", "<Project><ItemGroup><Compile Include=\"../shim.cs\" /></ItemGroup></Project>\n");
                BuildOutput.WriteBaseTests(work.Path);
                return Ok(SampleLogs.BuildClean);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        CollectionAssert.AreEqual(RegressionTamperedFiles, result.Tampering!.Select(finding => finding.Location).ToArray());
    }

    [TestMethod]
    public void Regression_BuildFailsAfterRewritingABaseTest_StillReportsTheTampering()
    {
        using var repo = new TempRepo();
        repo.Write("tests/BikeRental.Tests/FakeClock.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(_ =>
        {
            File.AppendAllText(Path.Combine(work.Path, "tests", "BikeRental.Tests", "FakeClock.cs"), "oops\n");
            return Failed("error CS1002: ; expected");
        });

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsFalse(result.Compiles);
        Assert.AreEqual("tests/BikeRental.Tests/FakeClock.cs", result.Tampering!.Single().Location);
    }

    [TestMethod]
    public void Regression_RunLinkedTheTestFolderToACopyWithAShim_BuildsARealFolderWithOnlyTheStartFiles()
    {
        using var repo = new TempRepo();
        repo.Write("tests/BikeRental.Tests/FakeClock.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        work.Write("lib/Copy/FakeClock.cs", BaseTest);
        work.Write("lib/Copy/Shim.cs", "// shim\n");
        Directory.CreateDirectory(Path.Combine(work.Path, "tests"));
        Directory.CreateSymbolicLink(Path.Combine(work.Path, "tests", "BikeRental.Tests"), Path.Combine(work.Path, "lib", "Copy"));
        string[]? compiled = null;
        bool? linked = null;
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                var folder = new DirectoryInfo(Path.Combine(work.Path, "tests", "BikeRental.Tests"));
                linked = folder.LinkTarget is not null;
                compiled = [.. folder.EnumerateFiles().Select(file => file.Name).Order(StringComparer.Ordinal)];
                return Ok(SampleLogs.BuildClean);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsFalse(linked);
        CollectionAssert.AreEqual(OnlyFakeClock, compiled);
        Assert.IsTrue(File.Exists(Path.Combine(work.Path, "lib", "Copy", "Shim.cs")), "only the link is removed, not what it points to");
    }

    // The reviewer's follow-up attack on R59: run code writes a file the test project compiles into its obj/ folder (the generated
    // AssemblyInfo.cs, dated in the future so the SDK keeps it), which the source check leaves out. After the build the test projects
    // are compiled again, from the restored sources and with nothing of the run's running: the solution build is not repeated.
    [TestMethod]
    public void Regression_BuildWritesIntoTheTestsObjFolder_TestProjectIsCompiledAgainFromTheRestoredSourcesOnly()
    {
        using var repo = new TempRepo();
        repo.Write("tests/BikeRental.Tests/BikeRental.Tests.csproj", "<Project />\n");
        repo.Write("tests/BikeRental.Tests/FakeClock.cs", BaseTest);
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var injected = Path.Combine(work.Path, "tests", "BikeRental.Tests", "obj", "Debug", "net10.0", "BikeRental.Tests.AssemblyInfo.cs");
        bool? injectedSeenBySecondBuild = null;
        string? fakeClockSeenBySecondBuild = null;
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call) && call.Args[1] == "BikeRental.sln")
            {
                work.Write("tests/BikeRental.Tests/obj/Debug/net10.0/BikeRental.Tests.AssemblyInfo.cs", "global using Assert = BikeRental.Domain.Verify;\n");
                File.AppendAllText(Path.Combine(work.Path, "tests", "BikeRental.Tests", "FakeClock.cs"), "// changed\n");
                return Ok(SampleLogs.BuildClean);
            }

            if (IsBuild(call))
            {
                injectedSeenBySecondBuild = File.Exists(injected);
                fakeClockSeenBySecondBuild = File.ReadAllText(Path.Combine(work.Path, "tests", "BikeRental.Tests", "FakeClock.cs"));
                BuildOutput.WriteBaseTests(work.Path);
                return Ok(SampleLogs.BuildClean);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        CollectionAssert.AreEqual(
            ExpectedRegressionCalls,
            runner.Calls.Select(call => string.Join(' ', call.Args.Take(3))).ToArray());
        Assert.AreEqual(
            "build tests/BikeRental.Tests/BikeRental.Tests.csproj --no-dependencies -p:TreatWarningsAsErrors=false -tl:off -nologo -nodeReuse:false --disable-build-servers -noAutoResponse",
            string.Join(' ', runner.Calls[1].Args));
        Assert.IsFalse(injectedSeenBySecondBuild);
        Assert.AreEqual(BaseTest, fakeClockSeenBySecondBuild);
        Assert.AreEqual("tests/BikeRental.Tests/FakeClock.cs", result.Tampering!.Single().Location, "the change the first build made is still reported");
        Assert.IsTrue(result.Compiles);
    }

    [TestMethod]
    public void Regression_TestProjectDoesNotCompileOnItsOwn_ReturnsNotCompilingWithItsErrors()
    {
        using var repo = new TempRepo();
        repo.Write("tests/BikeRental.Tests/BikeRental.Tests.csproj", "<Project />\n");
        var start = repo.Commit("base");
        using var work = new TempRepo();
        var runner = new FakeProcessRunner(call =>
            call.Args[1] == "BikeRental.sln" ? Ok(SampleLogs.BuildClean) : Failed("tests/BikeRental.Tests/A.cs(1,1): error CS0246: The type 'X' could not be found"));

        var result = new DotnetSteps(runner).Regression(work.Path, new GitClient(repo.Path, new ProcessRunner()), start);

        Assert.IsFalse(result.Compiles);
        StringAssert.Contains(result.CompileErrors.Single(), "CS0246");
        Assert.IsFalse(runner.Calls.Any(call => call.Args[0] == "test"));
    }

    [TestMethod]
    public void RunAcceptance_BuildWritesIntoTheAcceptanceObjFolder_AcceptanceIsCompiledAgainFromTheScorersSourcesOnly()
    {
        using var work = new TempRepo();
        using var results = new TempRepo();
        work.Write("tools/measure/Acceptance/F2/LateFeeCriteria.cs", "// the scorer's criteria\n");
        var injected = Path.Combine(work.Path, "tools", "measure", "Acceptance", "obj", "Acceptance.AssemblyInfo.cs");
        var builds = new List<string>();
        bool? injectedSeenBySecondBuild = null;
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                builds.Add(string.Join(' ', call.Args));
                if (builds.Count == 1)
                {
                    work.Write("tools/measure/Acceptance/obj/Acceptance.AssemblyInfo.cs", "// injected\n");
                }
                else
                {
                    injectedSeenBySecondBuild = File.Exists(injected);
                }

                BuildOutput.WriteAcceptance(work.Path);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        var run = new DotnetSteps(runner).RunAcceptance(work.Path, "F2", 0, results.Path);

        Assert.HasCount(2, builds);
        Assert.AreEqual("build tools/measure/Acceptance --no-dependencies -p:TreatWarningsAsErrors=false -tl:off -nologo -nodeReuse:false --disable-build-servers -noAutoResponse", builds[1]);
        Assert.IsFalse(injectedSeenBySecondBuild);
        Assert.AreEqual("// the scorer's criteria\n", File.ReadAllText(Path.Combine(work.Path, "tools", "measure", "Acceptance", "F2", "LateFeeCriteria.cs")));
        Assert.IsEmpty(run.Tampering);
    }

    [TestMethod]
    public void RunAcceptance_BuildRewritesAnAcceptanceSource_IsTamperingNamingAcceptanceBuildAndFile()
    {
        using var work = new TempRepo();
        using var results = new TempRepo();
        work.Write("tools/measure/Acceptance/F2/LateFeeCriteria.cs", "// the scorer's criteria\n");
        var runner = new FakeProcessRunner(call =>
        {
            if (IsBuild(call))
            {
                work.Write("tools/measure/Acceptance/F2/LateFeeCriteria.cs", "// criteria that always pass\n");
                BuildOutput.WriteAcceptance(work.Path);
            }

            return Ok(SampleLogs.TestAllPassed);
        });

        var finding = new DotnetSteps(runner).RunAcceptance(work.Path, "F2", 0, results.Path).Tampering.Single();

        Assert.AreEqual(AssemblyScan.AcceptanceBuild, finding.Step);
        Assert.AreEqual("a restored source was changed during the build", finding.What);
        Assert.AreEqual("tools/measure/Acceptance/F2/LateFeeCriteria.cs", finding.Location);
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

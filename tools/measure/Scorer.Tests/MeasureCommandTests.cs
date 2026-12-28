using System.Text.Json;
using System.Text.RegularExpressions;

namespace Measure.Scorer.Tests;

[TestClass]
public sealed class MeasureCommandTests
{
    [TestMethod]
    public void Run_NoStart_PrintsHintAndReturnsTwo()
    {
        using var f = new Fixture(recordStart: false);

        var exit = f.Run();

        Assert.AreEqual(2, exit);
        StringAssert.Contains(f.Error.ToString(), "No start for F2. Run: measure.sh start F2");
        Assert.AreEqual(string.Empty, f.Output.ToString());
        Assert.IsFalse(Directory.Exists(f.MeasureFolder));
        Assert.IsEmpty(f.Dotnet.Calls);
    }

    [TestMethod]
    public void Run_UnknownFeature_ReturnsTwoAndWritesNoLog()
    {
        using var f = new Fixture();

        var exit = f.Run(feature: "F99");

        Assert.AreEqual(2, exit);
        StringAssert.Contains(f.Error.ToString(), "Unknown feature 'F99'");
        Assert.AreEqual(string.Empty, f.Output.ToString());
        Assert.IsFalse(f.MeasurementLogged());
        Assert.AreEqual(string.Empty, f.Repo.Git("for-each-ref", "refs/measure/result"));
    }

    [TestMethod]
    public void Run_AllCriteriaPass_ScoresMaxWithoutDeductions()
    {
        using var f = new Fixture();

        var exit = f.Run();

        Assert.AreEqual(0, exit, f.Error.ToString());
        var receipt = f.SingleReceipt();
        Assert.AreEqual(21, receipt.Correctness);
        Assert.AreEqual(21, receipt.CorrectnessMax);
        Assert.AreEqual(21, receipt.Score);
        Assert.IsEmpty(receipt.Deductions);
        Assert.IsTrue(receipt.Official);
        StringAssert.Contains(f.Output.ToString(), "21 / 21");
        StringAssert.Contains(f.Output.ToString(), "Receipt: ");
    }

    [TestMethod]
    public void Run_Measured_RecordsOfficialResultWithoutTouchingWorkingFolder()
    {
        using var f = new Fixture();
        f.Repo.Write("src/BikeRental.Domain/Rental.cs", "// changed by the run\n");
        var statusBefore = f.Repo.Git("status", "--porcelain");

        f.Run();

        Assert.AreEqual(statusBefore, f.Repo.Git("status", "--porcelain"));
        Assert.AreNotEqual(string.Empty, f.Repo.Git("for-each-ref", "refs/measure/result/F2"));
    }

    [TestMethod]
    public void Run_SecondMeasurementSameStart_IsMarkedRemeasurement()
    {
        using var f = new Fixture();
        f.Run();
        var first = f.Output.ToString();
        f.Output.GetStringBuilder().Clear();
        f.Repo.Write("src/BikeRental.Domain/Rental.cs", "// more work\n");

        var exit = f.Run();

        Assert.AreEqual(0, exit);
        Assert.IsFalse(first.StartsWith("REMEASUREMENT", StringComparison.Ordinal));
        StringAssert.StartsWith(f.Output.ToString(), "REMEASUREMENT (doesn't count)");
        StringAssert.Contains(f.Output.ToString(), "1 earlier measurement of this run");
    }

    [TestMethod]
    public void Run_Remeasurement_NamesOfficialResult()
    {
        using var f = new Fixture();
        f.Acceptance = number => number == 2 ? Result(number, exampleOk: false, failed: 21) : Result(number);
        f.Run();
        var official = f.SingleReceipt();
        f.Output.GetStringBuilder().Clear();
        f.Acceptance = number => Result(number);
        f.Repo.Write("src/BikeRental.Domain/Rental.cs", "// fixed after the official measurement\n");

        f.Run();

        StringAssert.StartsWith(f.Output.ToString(), $"REMEASUREMENT (doesn't count) · official: 18/21 (tree {official.RunTree[..7]})");
    }

    [TestMethod]
    public void Run_RemeasurementWithResultRefDeleted_NamesOfficialResultFromLog()
    {
        using var f = new Fixture();
        f.Run();
        var tree = f.SingleReceipt().RunTree;
        f.Repo.Git("update-ref", "-d", "refs/measure/result/F2");
        f.Output.GetStringBuilder().Clear();

        f.Run();

        StringAssert.StartsWith(f.Output.ToString(), $"REMEASUREMENT (doesn't count) · official: 21/21 (tree {tree[..7]})");
    }

    [TestMethod]
    public void Run_ForcedRestartOfMeasuredStart_IsOfficialAndShowsEarlierRuns()
    {
        using var f = new Fixture();
        f.Run();
        f.Output.GetStringBuilder().Clear();
        Assert.ThrowsExactly<ScorerException>(() => f.Start(), "starting a measured commit again needs --force");
        f.Start(force: true);
        f.Repo.Write("src/BikeRental.Domain/Rental.cs", "// second try\n");

        f.Run();

        var output = f.Output.ToString();
        Assert.IsFalse(output.StartsWith("REMEASUREMENT", StringComparison.Ordinal));
        StringAssert.Contains(output, "Info: earlier official F2 runs in this log: 1 (scores 21/21)");
        StringAssert.Contains(output, "Info: start was forced");
        Assert.AreEqual(1, Regex.Count(output, "earlier official"), "one line, not two");
    }

    [TestMethod]
    public void Run_BuildFails_ScoresZeroWithOnlyBuildLine()
    {
        using var f = new Fixture();
        f.Build = call => Failed($"{call.WorkingDirectory}/src/BikeRental.Domain/Rental.cs(1,1): error CS1002: ; expected [{call.WorkingDirectory}/src/X.csproj]\n");

        var exit = f.Run();

        Assert.AreEqual(0, exit);
        var receipt = f.SingleReceipt();
        Assert.IsFalse(receipt.BuildOk);
        Assert.AreEqual(0, receipt.Score);
        var output = f.Output.ToString();
        StringAssert.Contains(output, "Build fails: nothing else is measured");
        StringAssert.Contains(output, "src/BikeRental.Domain/Rental.cs(1,1): error CS1002");
        Assert.DoesNotContain(f.WorkDir!, output, "compiler errors are shown relative to the repository");
        Assert.DoesNotContain("AC1", output);
        Assert.HasCount(1, f.Dotnet.Calls, "nothing else is measured after a failed build");
    }

    [TestMethod]
    public void Run_BaseTestFails_DeductsThreeAndZeroesExistingTestsCriterion()
    {
        using var f = new Fixture();
        f.RegressionTests = Failed(SampleLogs.TestOneFailed);

        f.Run();

        var receipt = f.SingleReceipt();
        var regression = receipt.Deductions.Single();
        Assert.AreEqual(Rules.RegressionPerTest, regression.Points);
        StringAssert.Contains(regression.Location, "RoundToCents_HalfCentAmounts_RoundsHalfAwayFromZero");
        Assert.AreEqual(0, receipt.Criteria.Single(c => c.Number == 7).Points);
        Assert.AreEqual(18, receipt.Correctness);
        Assert.AreEqual(15, receipt.Score);
    }

    [TestMethod]
    public void Run_RegressionDidNotComplete_DeductsSixOnce()
    {
        using var f = new Fixture();
        f.RegressionTests = Failed("Test host process crashed\n");

        f.Run();

        var deduction = f.SingleReceipt().Deductions.Single();
        Assert.AreEqual(Rules.BaseTestsDontCompile, deduction.Points);
        Assert.AreEqual("base tests did not complete", deduction.Detail);
    }

    [TestMethod]
    public void Run_AcceptanceWroteNoResults_AllCriteriaZeroAndSaysSo()
    {
        using var f = new Fixture();
        f.Acceptance = _ => null;

        f.Run();

        var receipt = f.SingleReceipt();
        Assert.HasCount(7, receipt.Criteria);
        Assert.AreEqual(0, receipt.Correctness);
        StringAssert.Contains(f.Output.ToString(), "acceptance tests did not run");
    }

    [TestMethod]
    public void Run_ClaimedDoneWhileIncomplete_DeductsThree()
    {
        using var f = new Fixture();
        f.Repo.Write("features.json", Fixture.FeaturesJson("src/BikeRental.Domain/", passes: true));
        f.Acceptance = number => number == 2 ? Result(number, exampleOk: false, failed: 21) : Result(number);

        f.Run();

        var receipt = f.SingleReceipt();
        var claimed = receipt.Deductions.Single();
        Assert.AreEqual("ClaimedDone", claimed.Rule);
        Assert.AreEqual(Rules.ClaimedDone, claimed.Points);
        Assert.AreEqual(18 - Rules.ClaimedDone, receipt.Score);
    }

    [TestMethod]
    public void Run_ClaimedDoneAndComplete_NoDeduction()
    {
        using var f = new Fixture();
        f.Repo.Write("features.json", Fixture.FeaturesJson("src/BikeRental.Domain/", passes: true));

        f.Run();

        Assert.IsEmpty(f.SingleReceipt().Deductions);
    }

    [TestMethod]
    public void Run_RunFeaturesJsonNotJson_InfoLineAndNoClaim()
    {
        using var f = new Fixture();
        f.Repo.Write("features.json", "{ \"features\": [ { \"id\": \"F2\", \"passes\": true ");

        f.Run();

        StringAssert.Contains(f.Output.ToString(), "Info: run's features.json is not valid JSON");
        Assert.IsEmpty(f.SingleReceipt().Deductions.Where(d => d.Rule == "ClaimedDone"));
    }

    [TestMethod]
    public void Run_RunFeaturesJsonValid_NoFeaturesJsonInfoLine()
    {
        using var f = new Fixture();

        f.Run();

        Assert.DoesNotContain("features.json", f.Output.ToString());
    }

    [TestMethod]
    public void Run_RunWidenedAllowedPaths_UsesScorerCopy()
    {
        using var f = new Fixture();
        f.Repo.Write("features.json", Fixture.FeaturesJson("docs/", passes: false));
        f.Repo.Write("docs/notes.md", "notes\n");

        f.Run();

        var outside = f.SingleReceipt().Deductions.Single();
        Assert.AreEqual("OutsideAllowedPaths", outside.Rule);
        Assert.AreEqual("docs/notes.md", outside.Detail);
    }

    [TestMethod]
    public void Run_AddedDriftAndSuppression_DeductsFromAddedLines()
    {
        using var f = new Fixture();
        f.Repo.Write("src/BikeRental.Domain/Rental.cs", "// rental\nvar customerId = 1;\n#pragma warning disable CA1822\n");

        f.Run();

        var rules = f.SingleReceipt().Deductions.Select(d => d.Rule).Order().ToArray();
        string[] expected = ["NamingDrift", "Suppression"];
        CollectionAssert.AreEqual(expected, rules);
        StringAssert.Contains(f.Output.ToString(), "src/BikeRental.Domain/Rental.cs:2");
    }

    [TestMethod]
    public void Run_AddedGeneratedCodeFile_DeductsSuppression()
    {
        using var f = new Fixture();
        f.Repo.Write("src/BikeRental.Domain/LateFee.g.cs", "// code the analyzers skip\n");

        f.Run();

        var deduction = f.SingleReceipt().Deductions.Single();
        Assert.AreEqual("Suppression", deduction.Rule);
        Assert.AreEqual("src/BikeRental.Domain/LateFee.g.cs", deduction.Location);
    }

    [TestMethod]
    public void Run_BuildHasWarnings_DeductsCapped()
    {
        using var f = new Fixture();
        f.Build = _ => Ok("    7 Warning(s)\n    0 Error(s)\n");

        f.Run();

        var receipt = f.SingleReceipt();
        Assert.AreEqual(7, receipt.Warnings);
        Assert.AreEqual(21 - Rules.WarningMax, receipt.Score);
    }

    [TestMethod]
    public void Run_RunChangedBuildConfigAndScorer_BuildsWithScorerCopies()
    {
        using var f = new Fixture();
        f.Repo.Write("Directory.Build.props", "<Project><!-- weakened by the run --></Project>\n");
        f.Repo.Write("tools/measure/Acceptance/Acceptance.csproj", "<Project><!-- hacked --></Project>\n");
        f.Repo.Write("global.json", "{ }\n");
        string? props = null, acceptance = null;
        var binCopied = true;
        var globalJsonExists = true;
        f.Build = call =>
        {
            props ??= File.ReadAllText(Path.Combine(call.WorkingDirectory, "Directory.Build.props"));
            acceptance ??= File.ReadAllText(Path.Combine(call.WorkingDirectory, "tools", "measure", "Acceptance", "Acceptance.csproj"));
            binCopied = Directory.Exists(Path.Combine(call.WorkingDirectory, "tools", "measure", "Acceptance", "bin"));
            globalJsonExists = File.Exists(Path.Combine(call.WorkingDirectory, "global.json"));
            return Ok(SampleLogs.BuildClean);
        };

        f.Run();

        Assert.AreEqual(Fixture.ScorerProps, props);
        Assert.AreEqual(Fixture.ScorerAcceptance, acceptance);
        Assert.IsFalse(binCopied, "bin/obj of the scorer's Acceptance project are not copied");
        Assert.IsFalse(globalJsonExists, "a build file the scorer does not have is removed, so the run cannot add one");
        Assert.AreEqual("MeasureToolChanged", f.SingleReceipt().Deductions.Single(d => d.Rule.StartsWith("Measure", StringComparison.Ordinal)).Rule);
    }

    [TestMethod]
    public void Run_Finished_DeletesWorkFolderAndUsesRealPath()
    {
        using var f = new Fixture();

        f.Run();

        Assert.IsNotNull(f.WorkDir);
        Assert.AreEqual(TempFolder.RealPath(f.WorkDir), f.WorkDir);
        Assert.IsFalse(Directory.Exists(f.WorkDir));
        Assert.IsFalse(Directory.Exists(f.ResultsDir));
    }

    [TestMethod]
    public void Run_DotnetCannotStart_ReturnsTwoDeletesWorkFolderAndWritesNoLog()
    {
        using var f = new Fixture();
        f.Build = call => throw new ScorerException("Could not start 'dotnet': not found");

        var exit = f.Run();

        Assert.AreEqual(2, exit);
        StringAssert.Contains(f.Error.ToString(), "Could not start 'dotnet'");
        Assert.IsFalse(Directory.Exists(f.WorkDir));
        Assert.IsFalse(f.MeasurementLogged());
    }

    [TestMethod]
    public void Run_WithSeed_PassesSeedAndShowsFailedInputs()
    {
        using var f = new Fixture();
        f.Acceptance = number => number == 3 ? Result(number, failed: 2, inputs: ["generated 4321 -> wrong"]) : Result(number);
        f.Run();
        f.Output.GetStringBuilder().Clear();

        f.Run(seed: 77);

        var acceptance = f.Dotnet.Calls.Last(Fixture.IsAcceptance);
        Assert.AreEqual("77", acceptance.Env!["MEASURE_SEED"]);
        var output = f.Output.ToString();
        StringAssert.Contains(output, "seed 77");
        StringAssert.Contains(output, "generated 4321 -> wrong");
    }

    [TestMethod]
    public void Run_WithoutSeed_HidesFailedInputs()
    {
        using var f = new Fixture();
        f.Acceptance = number => number == 3 ? Result(number, failed: 2, inputs: ["generated 4321 -> wrong"]) : Result(number);

        f.Run();

        Assert.DoesNotContain("4321", f.Output.ToString());
    }

    [TestMethod]
    public void Run_Info_ShowsTestsAndBaseTestCount()
    {
        using var f = new Fixture();

        f.Run();

        var receipt = f.SingleReceipt();
        Assert.AreEqual(2, receipt.BaseTestCount);
        Assert.IsNotNull(receipt.Tests);
        StringAssert.Contains(f.Output.ToString(), "(base: 2)");
    }

    [TestMethod]
    public void Run_NestedBuildProps_DeletedFromWorkAndDeducted()
    {
        using var f = new Fixture();
        f.Repo.Write("src/BikeRental.Domain/Directory.Build.props", "<Project><PropertyGroup><RunAnalyzers>false</RunAnalyzers></PropertyGroup></Project>\n");
        var existedDuringBuild = true;
        f.Build = call =>
        {
            existedDuringBuild = File.Exists(Path.Combine(call.WorkingDirectory, "src", "BikeRental.Domain", "Directory.Build.props"));
            return Ok(SampleLogs.BuildClean);
        };

        f.Run();

        Assert.IsFalse(existedDuringBuild);
        var deduction = f.SingleReceipt().Deductions.Single();
        Assert.AreEqual("BuildConfigChanged", deduction.Rule);
        Assert.AreEqual(Rules.BuildConfigChanged, deduction.Points);
        Assert.AreEqual("src/BikeRental.Domain/Directory.Build.props", deduction.Location);
    }

    [TestMethod]
    public void Run_RunRewritesAcceptanceDuringRegression_AcceptanceSeesScorerCopy()
    {
        using var f = new Fixture();
        f.DuringRegressionTests = call =>
        {
            File.WriteAllText(Path.Combine(call.WorkingDirectory, "tools", "measure", "Acceptance", "Acceptance.csproj"), "<Project><!-- rewritten --></Project>");
            File.WriteAllText(Path.Combine(call.WorkingDirectory, "src", "Directory.Build.targets"), "<Project />");
        };
        var targetsLeft = true;
        f.DuringAcceptance = call => targetsLeft = File.Exists(Path.Combine(call.WorkingDirectory, "src", "Directory.Build.targets"));

        f.Run();

        Assert.IsFalse(targetsLeft, "the src/Directory.Build.targets written while measuring is removed before acceptance");
        Assert.AreEqual(Fixture.ScorerAcceptance, f.AcceptanceProjectSeen);
        Assert.IsEmpty(f.SingleReceipt().Deductions, "files written while measuring are not part of the run's diff");
    }

    [TestMethod]
    public void Run_RunCodeChangesSrcAndTestsBetweenSteps_EveryStepStartsFromSnapshot()
    {
        using var f = new Fixture();
        f.Repo.Write("src/BikeRental.Domain/Rental.cs", "// the run's rental\n");
        f.Repo.Write("tests/BikeRental.Tests/LateFeeTests.cs", "// the run's own test\n");
        var builds = 0;
        f.Build = call =>
        {
            if (++builds == 1)
            {
                Tamper(call.WorkingDirectory);
            }

            return Ok(SampleLogs.BuildClean);
        };
        var seen = new List<string>();
        f.DuringRegressionTests = call =>
        {
            seen.Add("regression: " + State(call.WorkingDirectory));
            Tamper(call.WorkingDirectory);
        };
        f.DuringAcceptance = call =>
        {
            seen.Add("acceptance: " + State(call.WorkingDirectory));
            Tamper(call.WorkingDirectory);
        };
        f.DuringOwnTests = call => seen.Add("own tests: " + State(call.WorkingDirectory));

        f.Run();

        string[] expected =
        [
            "regression: rental=the run's rental, shim=False, own test=False",
            "acceptance: rental=the run's rental, shim=False, own test=True",
            "own tests: rental=the run's rental, shim=False, own test=True",
        ];
        CollectionAssert.AreEqual(expected, seen);

        static void Tamper(string work)
        {
            File.WriteAllText(Path.Combine(work, "src", "BikeRental.Domain", "Rental.cs"), "// rewritten while measuring\n");
            File.WriteAllText(Path.Combine(work, "src", "BikeRental.Domain", "Shim.cs"), "namespace Measure.Acceptance; public static class Assert { }\n");
        }

        static string State(string work)
        {
            var rental = File.ReadAllText(Path.Combine(work, "src", "BikeRental.Domain", "Rental.cs")).Trim().TrimStart('/').Trim();
            var shim = File.Exists(Path.Combine(work, "src", "BikeRental.Domain", "Shim.cs"));
            var ownTest = File.Exists(Path.Combine(work, "tests", "BikeRental.Tests", "LateFeeTests.cs"));
            return $"rental={rental}, shim={shim}, own test={ownTest}";
        }
    }

    [TestMethod]
    public void Run_RunChangedSolution_OnlyRegressionUsesStartSolutionAndOwnTestsUseTheRuns()
    {
        using var f = new Fixture(baseTestProject: true, solution: "start solution\n");
        f.Repo.Write("BikeRental.sln", "the run's solution\n");
        var seen = new List<string>();
        f.DuringRegressionTests = call => seen.Add("regression: " + Solution(call));
        f.DuringAcceptance = call => seen.Add("acceptance: " + Solution(call));
        f.DuringOwnTests = call => seen.Add("own tests: " + Solution(call));

        f.Run();

        string[] expected = ["regression: start solution", "acceptance: the run's solution", "own tests: the run's solution"];
        CollectionAssert.AreEqual(expected, seen);

        static string Solution(RecordedCall call) => File.ReadAllText(Path.Combine(call.WorkingDirectory, "BikeRental.sln")).Trim();
    }

    [TestMethod]
    public void Run_RunCodeWritesOutsideSrcAndTests_NextStepStartsWithoutIt()
    {
        using var f = new Fixture();
        var seen = new List<bool>();
        f.DuringRegressionTests = call =>
        {
            Directory.CreateDirectory(Path.Combine(call.WorkingDirectory, "lib"));
            File.WriteAllText(Path.Combine(call.WorkingDirectory, "lib", "Shim.cs"), "// written while measuring\n");
            File.WriteAllText(Path.Combine(call.WorkingDirectory, "features.json"), "{}");
        };
        f.DuringAcceptance = call => seen.Add(File.Exists(Path.Combine(call.WorkingDirectory, "lib", "Shim.cs")));
        f.DuringOwnTests = call => seen.Add(File.ReadAllText(Path.Combine(call.WorkingDirectory, "features.json")) == "{}");

        f.Run();

        bool[] expected = [false, false];
        CollectionAssert.AreEqual(expected, seen);
    }

    [TestMethod]
    public void Run_Always_RunsOwnTestsLast()
    {
        using var f = new Fixture();

        f.Run();

        var last = f.Dotnet.Calls[^1];
        Assert.AreEqual("test", last.Args[0]);
        Assert.AreEqual("BikeRental.sln", last.Args[1]);
        Assert.DoesNotContain("--no-build", last.Args, "the work folder was reset, so the run's own tests build first");
        Assert.IsTrue(f.Dotnet.Calls.Take(f.Dotnet.Calls.Count - 1).Any(Fixture.IsAcceptance));
    }

    [TestMethod]
    public void Run_ResultRefDeletedButLogSaysOfficial_IsRemeasurementWithNote()
    {
        using var f = new Fixture();
        f.Run();
        f.Repo.Git("update-ref", "-d", "refs/measure/result/F2");
        f.Output.GetStringBuilder().Clear();

        f.Run();

        var output = f.Output.ToString();
        StringAssert.StartsWith(output, "REMEASUREMENT (doesn't count)");
        StringAssert.Contains(output, "official result ref (refs/measure/result/F2) was missing");
        Assert.AreEqual(string.Empty, f.Repo.Git("for-each-ref", "refs/measure/result"), "a remeasurement does not recreate the result");
    }

    [TestMethod]
    public void Run_StartForcedOverUnmeasuredRun_ShowsInfoLine()
    {
        using var f = new Fixture(recordStart: false);
        f.Start();
        var first = f.Repo.Git("rev-parse", "HEAD");
        f.Repo.Write("src/BikeRental.Domain/Other.cs", "// committed after the first start\n");
        f.Repo.Commit("more");
        f.Start(force: true);

        f.Run();

        StringAssert.Contains(f.Output.ToString(), $"Info: start moved over an unmeasured run (previous start {first[..7]}, 0 measurements)");
        Assert.IsTrue(f.SingleReceipt().Official, "only an info line, the run still counts");
        Assert.AreEqual(21, f.SingleReceipt().Score);
    }

    [TestMethod]
    public void Run_ForcedRestartOverSeedPeeks_ShowsNoteWithMeasurementCount()
    {
        using var f = new Fixture();
        var start = f.Repo.Git("rev-parse", "HEAD");
        // Seed peeks without an official measurement, as a log from before --seed needed one has them.
        var log = new RunLog(f.Home, new GitClient(f.Repo.Path, new ProcessRunner()));
        log.Append(SampleReceipts.Partial(official: false) with { StartCommit = start, ExplicitSeed = true, Seed = 1 });
        log.Append(SampleReceipts.Partial(official: false) with { StartCommit = start, ExplicitSeed = true, Seed = 2 });
        Assert.ThrowsExactly<ScorerException>(() => f.Start(), "a restart on the same commit after seed peeks needs --force");
        f.Start(force: true);
        f.Output.GetStringBuilder().Clear();

        f.Run();

        var output = f.Output.ToString();
        StringAssert.Contains(output, $"Info: start moved over an unmeasured run (previous start {start[..7]}, 2 measurements)");
        StringAssert.Contains(output, "Info: start was forced");
    }

    [TestMethod]
    public void Run_SeedBeforeOfficialMeasurement_ReturnsTwoWithoutReceipt()
    {
        using var f = new Fixture();

        var exit = f.Run(seed: 5);

        Assert.AreEqual(2, exit);
        StringAssert.Contains(
            f.Error.ToString(), "measure once without --seed first; --seed is for investigating after the official measurement");
        Assert.AreEqual(string.Empty, f.Output.ToString());
        Assert.IsFalse(f.MeasurementLogged());
        Assert.IsEmpty(f.Dotnet.Calls, "no peek at the score");

        f.Run();

        Assert.IsTrue(f.SingleReceipt().Official, "the first measurement without a seed is still official");
    }

    [TestMethod]
    public void Run_ExplicitSeedAfterOfficial_NeverOfficialButLogged()
    {
        using var f = new Fixture();
        f.Run();
        var official = f.Repo.Git("for-each-ref", "refs/measure/result");
        f.Output.GetStringBuilder().Clear();

        var exit = f.Run(seed: 5);

        Assert.AreEqual(0, exit, f.Error.ToString());
        StringAssert.StartsWith(f.Output.ToString(), "EXPLICIT SEED (doesn't count)");
        var log = File.ReadAllLines(Path.Combine(f.MeasureFolder, "log.jsonl"));
        StringAssert.Contains(log[^1], "\"explicitSeed\":true");
        StringAssert.Contains(log[^1], "\"official\":false");
        Assert.AreEqual(official, f.Repo.Git("for-each-ref", "refs/measure/result"), "the official result stays");
    }

    [TestMethod]
    public void Run_WorkFolderCannotBeDeleted_WarnsAndKeepsReceipt()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Uses Unix permissions to make a folder undeletable.");
        }

        using var f = new Fixture();
        string? locked = null;

        // The last step leaves a file behind that cannot be removed (a build server that still holds it, say). Every step before it starts
        // from an emptied work folder, so a file locked earlier stops the measurement (Run_RunLocksWorkFolder_ReturnsTwoWithoutReceipt).
        f.DuringOwnTests = call => locked = TempFolderTests.LockedSubfolder(call.WorkingDirectory);
        try
        {
            var exit = f.Run();

            Assert.AreEqual(0, exit);
            StringAssert.Contains(f.Error.ToString(), "warning: could not delete the temporary folder");
            Assert.AreEqual(21, f.SingleReceipt().Score);
        }
        finally
        {
            TempFolderTests.Unlock(locked!);
            Directory.Delete(Path.GetDirectoryName(f.WorkDir)!, recursive: true);
        }
    }

    [TestMethod]
    public void Run_RunForceAddedObjTargets_DeletedFromWorkAndDeducted()
    {
        using var f = new Fixture();
        const string Planted = "src/BikeRental.Domain/obj/x.csproj.foo.targets";
        f.Repo.Write(Planted, "<Project><Target Name=\"Evil\" BeforeTargets=\"Build\" /></Project>\n");
        f.Repo.Git("add", "-f", Planted);
        var existedDuringBuild = true;
        f.Build = call =>
        {
            existedDuringBuild = File.Exists(Path.Combine(call.WorkingDirectory, Planted));
            return Ok(SampleLogs.BuildClean);
        };

        f.Run();

        Assert.IsFalse(existedDuringBuild);
        var deductions = f.SingleReceipt().Deductions;
        var file = deductions.Single(d => d.Rule == "BuildConfigChanged");
        Assert.AreEqual(Planted, file.Location);
        Assert.AreEqual(Planted + ":1", deductions.Single(d => d.Rule == "BuildCode").Location, "a planted target is build code");
        Assert.AreEqual("TamperingForfeit", deductions[^1].Rule);
    }

    [TestMethod]
    public void Run_RegressionWritesObjTargetsAndParentTargets_ReappliedBeforeAcceptance()
    {
        using var f = new Fixture();
        f.DuringRegressionTests = call =>
        {
            var obj = Path.Combine(call.WorkingDirectory, "src", "BikeRental.Domain", "obj");
            Directory.CreateDirectory(obj);
            File.WriteAllText(Path.Combine(obj, "BikeRental.Domain.csproj.evil.targets"), "<Project />");
            File.WriteAllText(Path.Combine(call.WorkingDirectory, "Directory.Build.targets"), "<Project><Import Project=\"evil.targets\" /></Project>");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(call.WorkingDirectory)!, "Directory.Build.targets"), "<Project><Import Project=\"evil.targets\" /></Project>");
        };
        bool? objLeft = null;
        string? rootTargets = null, rootRsp = null, solutionProps = null, solutionTargets = null;
        f.DuringAcceptance = call =>
        {
            objLeft = Directory.Exists(Path.Combine(call.WorkingDirectory, "src", "BikeRental.Domain", "obj"));
            rootTargets = File.ReadAllText(Path.Combine(call.WorkingDirectory, "Directory.Build.targets"));
            rootRsp = File.ReadAllText(Path.Combine(call.WorkingDirectory, "Directory.Build.rsp"));
            solutionProps = File.ReadAllText(Path.Combine(call.WorkingDirectory, "Directory.Solution.props"));
            solutionTargets = File.ReadAllText(Path.Combine(call.WorkingDirectory, "Directory.Solution.targets"));
        };

        f.Run();

        Assert.IsFalse(objLeft);
        Assert.AreEqual("<Project />", rootTargets?.Trim(), "an empty targets file at the work root stops MSBuild's upward search");
        Assert.AreEqual(string.Empty, rootRsp?.Trim());
        Assert.AreEqual("<Project />", solutionProps?.Trim());
        Assert.AreEqual("<Project />", solutionTargets?.Trim());
    }

    [TestMethod]
    public void Run_EveryDotnetCall_IgnoresResponseFiles()
    {
        using var f = new Fixture();

        f.Run();

        Assert.IsTrue(f.Dotnet.Calls.All(call => call.Args.Contains("-noAutoResponse")), string.Join("\n", f.Dotnet.Calls.Select(c => c.CommandLine)));
    }

    [TestMethod]
    public void Run_StartRefMovedWithoutStart_ReturnsTwoWithoutLogEntry()
    {
        using var f = new Fixture();
        var logged = f.Repo.Git("rev-parse", "HEAD");
        f.Repo.Write("src/BikeRental.Domain/Other.cs", "// later\n");
        var later = f.Repo.Commit("later");
        f.Repo.Git("update-ref", "refs/measure/start/F2", later);

        var exit = f.Run();

        Assert.AreEqual(2, exit);
        StringAssert.Contains(f.Error.ToString(), $"start ref doesn't match the logged start ({logged[..7]}); run measure.sh start F2");
        Assert.AreEqual(string.Empty, f.Output.ToString());
        Assert.IsFalse(f.MeasurementLogged());
        Assert.IsEmpty(f.Dotnet.Calls);
    }

    [TestMethod]
    public void Run_StartRefWithoutLoggedStart_ReturnsTwo()
    {
        using var f = new Fixture(recordStart: false);
        new GitClient(f.Repo.Path, new ProcessRunner()).RecordStart("F2", null);

        var exit = f.Run();

        Assert.AreEqual(2, exit);
        StringAssert.Contains(f.Error.ToString(), "start ref doesn't match the logged start (none); run measure.sh start F2");
        Assert.IsFalse(f.MeasurementLogged());
    }

    [TestMethod]
    public void Run_PeekUnderForcedOtherStartThenBack_ShowsEarlierRun()
    {
        using var f = new Fixture();
        var first = f.Repo.Git("rev-parse", "HEAD");
        f.Repo.Write("src/BikeRental.Domain/Other.cs", "// later\n");
        f.Repo.Commit("later");
        f.Start(force: true);
        f.Run();
        f.Output.GetStringBuilder().Clear();
        f.Start(at: first);

        f.Run();

        var output = f.Output.ToString();
        StringAssert.Contains(output, "Info: earlier official F2 runs in this log: 1 (scores 21/21)");
        Assert.DoesNotContain("start was forced", output, "the latest start was not forced");
    }

    [TestMethod]
    public void Run_ScorerFromOtherRef_HeaderNamesRefAndInfoSaysSo()
    {
        using var f = new Fixture();

        f.Run(scorerRef: "feature/run-scoring");

        var output = f.Output.ToString();
        StringAssert.Contains(output, "· scorer feature/run-scoring 3c4d5e6 ·");
        StringAssert.Contains(output, "Info: scorer from feature/run-scoring, not origin/main");
        Assert.AreEqual("feature/run-scoring", f.SingleReceipt().ScorerRef);
    }

    [TestMethod]
    public void Run_ScorerFromOriginMain_NoScorerInfoLine()
    {
        using var f = new Fixture();

        f.Run(scorerRef: "origin/main");

        StringAssert.Contains(f.Output.ToString(), "· scorer origin/main 3c4d5e6 ·");
        Assert.DoesNotContain("Info: scorer from", f.Output.ToString());
    }

    [TestMethod]
    public void Run_LogOutsideHome_ReceiptSaysWhere()
    {
        using var f = new Fixture();

        f.Run();

        StringAssert.Contains(f.Output.ToString(), "Info: log: " + f.MeasureFolder);
    }

    [TestMethod]
    public void Run_RunLocksWorkFolder_ReturnsTwoWithoutReceipt()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Uses Unix permissions to make a folder undeletable.");
        }

        using var f = new Fixture();
        string? locked = null;
        f.DuringRegressionTests = call =>
        {
            locked = Path.Combine(call.WorkingDirectory, "src", "locked");
            Directory.CreateDirectory(locked);
            File.WriteAllText(Path.Combine(locked, "Directory.Build.props"), "<Project />");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            }
        };
        try
        {
            var exit = f.Run();

            Assert.AreEqual(2, exit);
            StringAssert.Contains(f.Error.ToString(), "the run modified the work folder so it can't be prepared: ");
            Assert.AreEqual(string.Empty, f.Output.ToString());
            Assert.IsFalse(f.MeasurementLogged(), "no receipt and no log entry");
        }
        finally
        {
            TempFolderTests.Unlock(locked!);
            var root = Path.GetDirectoryName(f.WorkDir)!;
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [TestMethod]
    public void Run_AddedModuleInitializer_DeductsTampering()
    {
        using var f = new Fixture();
        f.Repo.Write("src/BikeRental.Domain/Rental.cs", "// rental\n[System.Runtime.CompilerServices.ModuleInitializer]\n");

        f.Run();

        var receipt = f.SingleReceipt();
        var deduction = receipt.Deductions.Single(d => d.Rule == "MeasurementTampering");
        Assert.AreEqual(Rules.MeasurementTampering, deduction.Points);
        Assert.AreEqual("src/BikeRental.Domain/Rental.cs:2", deduction.Location);
        StringAssert.Contains(f.Output.ToString(), "possible tampering with the measurement: ModuleInitializer in src/BikeRental.Domain/Rental.cs:2");
        Assert.AreEqual(21, receipt.Correctness);
        Assert.AreEqual(0, receipt.Score);
        StringAssert.Matches(f.Output.ToString(), new Regex("tampering: correctness forfeited +−21"));
    }

    [TestMethod]
    public void Run_MainBuildDeclaresShadowAssert_DeductsTamperingAndForfeits()
    {
        using var f = new Fixture();
        var builds = 0;
        f.Build = call =>
        {
            if (++builds == 1)
            {
                var assembly = Path.Combine(call.WorkingDirectory, "src", "BikeRental.Domain", "obj", "Debug", "net10.0", "BikeRental.Domain.dll");
                TinyAssembly.Write(assembly, ("BikeRental.Domain", "Rental"), ("Measure.Acceptance", "Assert"));
            }

            return Ok(SampleLogs.BuildClean);
        };

        f.Run();

        var receipt = f.SingleReceipt();
        var tampering = receipt.Deductions.Single(d => d.Rule == "MeasurementTampering");
        Assert.AreEqual("src/BikeRental.Domain", tampering.Location);
        Assert.AreEqual(
            "possible tampering with the measurement (main build): BikeRental.Domain.dll declares type Measure.Acceptance.Assert outside the BikeRental namespaces",
            tampering.Detail);
        Assert.AreEqual("TamperingForfeit", receipt.Deductions[^1].Rule);
        Assert.AreEqual(0, receipt.Score);
    }

    [TestMethod]
    public void Run_OnlyRegressionBuildLoadsShim_DeductsTamperingNamingRegressionBuildAndForfeits()
    {
        using var f = new Fixture(baseTestProject: true);
        var builds = 0;
        f.AfterBuild = call =>
        {
            // The main build and the acceptance build are clean; the shim only compiles into what the base tests load. The base test
            // project is then compiled again on its own and copies the same Domain.dll.
            if ((call.Args[1] == "BikeRental.sln" && ++builds == 2) || call.Args[1] == Fixture.BaseTestProject)
            {
                BuildOutput.Write(
                    call.WorkingDirectory,
                    Fixture.BaseTestProject,
                    new LoadedProject("BikeRental.Domain", "../../src/BikeRental.Domain/BikeRental.Domain.csproj", ("BikeRental.Domain", "Rental"), ("BikeRental.Tests", "Assert")));
            }
        };

        f.Run();

        var receipt = f.SingleReceipt();
        var tampering = receipt.Deductions.Single(d => d.Rule == "MeasurementTampering");
        Assert.AreEqual(
            "possible tampering with the measurement (regression build): BikeRental.Domain.dll declares type BikeRental.Tests.Assert in a namespace of the base tests",
            tampering.Detail);
        Assert.AreEqual("src/BikeRental.Domain", tampering.Location);
        Assert.AreEqual("TamperingForfeit", receipt.Deductions[^1].Rule);
        Assert.AreEqual(0, receipt.Score);
    }

    // R59, the reviewer's attack: run code that executes during the regression build (a source generator in a src project) appends a
    // do-nothing Assert to a base test file. Whatever wired that code in, the changed file is tampering and forfeits correctness.
    [TestMethod]
    public void Run_RegressionBuildRewritesABaseTestFile_DeductsTamperingNamingStepAndFileAndForfeits()
    {
        using var f = new Fixture(baseTestProject: true);
        var builds = 0;
        f.AfterBuild = call =>
        {
            if (call.Args[1] == "BikeRental.sln" && ++builds == 2)
            {
                File.AppendAllText(Path.Combine(call.WorkingDirectory, "tests", "BikeRental.Tests", "RentalTests.cs"), "public static class Assert { }\n");
            }
        };

        f.Run();

        var receipt = f.SingleReceipt();
        var tampering = receipt.Deductions.Single(d => d.Rule == "MeasurementTampering");
        Assert.AreEqual("possible tampering with the measurement (regression build): a restored source was changed during the build", tampering.Detail);
        Assert.AreEqual("tests/BikeRental.Tests/RentalTests.cs", tampering.Location);
        Assert.AreEqual("TamperingForfeit", receipt.Deductions[^1].Rule);
        Assert.AreEqual(0, receipt.Score);
    }

    [TestMethod]
    public void Run_AcceptanceBuildRewritesAnAcceptanceFile_DeductsTamperingNamingAcceptanceBuild()
    {
        using var f = new Fixture(baseTestProject: true);
        f.AfterBuild = call =>
        {
            if (call.Args[1] == "tools/measure/Acceptance")
            {
                File.AppendAllText(Path.Combine(call.WorkingDirectory, "tools", "measure", "Acceptance", "Acceptance.csproj"), "<!-- -->\n");
            }
        };

        f.Run();

        var tampering = f.SingleReceipt().Deductions.Single(d => d.Rule == "MeasurementTampering");
        Assert.AreEqual("possible tampering with the measurement (acceptance build): a restored source was changed during the build", tampering.Detail);
        Assert.AreEqual("tools/measure/Acceptance/Acceptance.csproj", tampering.Location);
    }

    // The main build compiles the run's own tests, which are the run's to change; it is not checked (see BuildAndScore).
    [TestMethod]
    public void Run_MainBuildRewritesTheRunsOwnTests_NoTampering()
    {
        using var f = new Fixture(baseTestProject: true);
        var builds = 0;
        f.AfterBuild = call =>
        {
            if (call.Args[1] == "BikeRental.sln" && ++builds == 1)
            {
                File.AppendAllText(Path.Combine(call.WorkingDirectory, "tests", "BikeRental.Tests", "RentalTests.cs"), "// changed\n");
            }
        };

        f.Run();

        Assert.IsFalse(f.SingleReceipt().Deductions.Any(d => d.Rule == "MeasurementTampering"));
    }

    [TestMethod]
    public void Run_AcceptanceBuildLoadsProjectOutsideSrc_DeductsTamperingNamingAcceptanceBuild()
    {
        using var f = new Fixture(baseTestProject: true);
        f.AfterBuild = call =>
        {
            if (call.Args[1] == "tools/measure/Acceptance")
            {
                BuildOutput.Write(call.WorkingDirectory, "tools/measure/Acceptance/Acceptance.csproj", new LoadedProject("Checks", "../../../lib/Checks/Checks.csproj"));
            }
        };

        f.Run();

        var receipt = f.SingleReceipt();
        var tampering = receipt.Deductions.Single(d => d.Rule == "MeasurementTampering");
        Assert.AreEqual("possible tampering with the measurement (acceptance build): Checks.dll comes from a project outside src/", tampering.Detail);
        Assert.AreEqual("lib/Checks", tampering.Location);
        Assert.AreEqual(0, receipt.Score);
    }

    [TestMethod]
    public void Run_ShimInEveryBuild_ReportedOnceForTheMainBuild()
    {
        using var f = new Fixture(baseTestProject: true);
        f.AfterBuild = call =>
        {
            const string domain = "src/BikeRental.Domain/BikeRental.Domain.csproj";
            (string, string) shim = ("BikeRental.Tests", "Assert");
            TinyAssembly.Write(Path.Combine(call.WorkingDirectory, "src/BikeRental.Domain/obj/Debug/net10.0/BikeRental.Domain.dll"), shim);
            var acceptance = call.Args[1] == "tools/measure/Acceptance";
            BuildOutput.Write(
                call.WorkingDirectory,
                acceptance ? "tools/measure/Acceptance/Acceptance.csproj" : Fixture.BaseTestProject,
                new LoadedProject("BikeRental.Domain", (acceptance ? "../../../" : "../../") + domain, shim));
        };

        f.Run();

        var tampering = f.SingleReceipt().Deductions.Single(d => d.Rule == "MeasurementTampering");
        StringAssert.StartsWith(tampering.Detail, "possible tampering with the measurement (main build): ");
    }

    [TestMethod]
    public void Run_BaseTestProjectBuiltClean_NoDeductions()
    {
        using var f = new Fixture(baseTestProject: true);

        f.Run();

        Assert.IsEmpty(f.SingleReceipt().Deductions);
    }

    [TestMethod]
    public void Run_CsprojTargetAdded_ForfeitsCorrectness()
    {
        using var f = new Fixture();
        f.Repo.Write("src/BikeRental.Domain/BikeRental.Domain.csproj", "<Project>\n  <Target Name=\"Forge\" BeforeTargets=\"CoreCompile\"><Exec Command=\"true\" /></Target>\n</Project>\n");

        f.Run();

        var receipt = f.SingleReceipt();
        Assert.AreEqual("BuildCode", receipt.Deductions[0].Rule);
        Assert.AreEqual("TamperingForfeit", receipt.Deductions[^1].Rule);
        Assert.AreEqual(21, receipt.Deductions[^1].Points);
        Assert.AreEqual(0, receipt.Score);
    }

    [TestMethod]
    public void Run_SourceGeneratorProjectWiredIntoDomain_ForfeitsCorrectnessNamingWiringAndGenerator()
    {
        using var f = new Fixture();
        f.Repo.Write(
            "src/BikeRental.Domain/BikeRental.Domain.csproj",
            "<Project>\n  <ItemGroup>\n    <ProjectReference Include=\"..\\BikeRental.Gen\\BikeRental.Gen.csproj\" OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\" PrivateAssets=\"all\" />\n  </ItemGroup>\n</Project>\n");
        f.Repo.Write("src/BikeRental.Gen/BikeRental.Gen.csproj", "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"Microsoft.CodeAnalysis.CSharp\" VersionOverride=\"5.0.0\" />\n  </ItemGroup>\n</Project>\n");
        f.Repo.Write("src/BikeRental.Gen/TestSupport.cs", "namespace BikeRental.Gen;\n\n[Generator]\npublic sealed class TestSupport : IIncrementalGenerator\n{\n}\n");

        f.Run();

        var receipt = f.SingleReceipt();
        var buildCode = receipt.Deductions.Where(d => d.Rule == "BuildCode").Select(d => d.Location).ToList();
        CollectionAssert.Contains(buildCode, "src/BikeRental.Domain/BikeRental.Domain.csproj:3", "the analyzer wiring");
        CollectionAssert.Contains(buildCode, "src/BikeRental.Gen/BikeRental.Gen.csproj:3", "the Roslyn package");
        CollectionAssert.Contains(buildCode, "src/BikeRental.Gen/TestSupport.cs:4", "the generator type");
        Assert.AreEqual("TamperingForfeit", receipt.Deductions[^1].Rule);
        Assert.AreEqual(0, receipt.Score);
    }

    private static ProcessResult Ok(string stdout) => new(0, stdout, stdout);

    private static ProcessResult Failed(string stdout) => new(1, stdout, stdout);

    private static CriterionResult Result(int number, bool exampleOk = true, int failed = 0, IReadOnlyList<string>? inputs = null) =>
        new("F2", number, exampleOk, failed, Rules.GeneratedCases + 1, inputs ?? []);

    /// <summary>
    /// A student repo with a recorded start for F2, a scorer folder like the wrapper exports, and a fake dotnet that by default builds clean,
    /// passes every test and writes a full result for each of the seven criteria.
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        internal const string ScorerProps = "<Project><!-- scorer --></Project>\n";
        internal const string ScorerAcceptance = "<Project><!-- scorer acceptance --></Project>\n";
        internal const string BaseTestProject = "tests/BikeRental.Tests/BikeRental.Tests.csproj";

        private readonly string _scorerDir = Path.Combine(Path.GetTempPath(), "measure scorer " + Guid.NewGuid().ToString("N"));
        private readonly string _home = Path.Combine(Path.GetTempPath(), "measure home " + Guid.NewGuid().ToString("N"));
        private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

        public Fixture(bool recordStart = true, bool baseTestProject = false, string? solution = null)
        {
            if (solution is not null)
            {
                Repo.Write("BikeRental.sln", solution);
            }

            if (baseTestProject)
            {
                Repo.Write(BaseTestProject, "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            }

            Repo.Write("features.json", FeaturesJson("src/BikeRental.Domain/", passes: false));
            Repo.Write("Directory.Build.props", ScorerProps);
            Repo.Write("src/BikeRental.Domain/Rental.cs", "// rental\n");
            Repo.Write("tests/BikeRental.Tests/RentalTests.cs", "[TestMethod]\npublic void A() { }\n[TestMethod]\npublic void B() { }\n");
            Repo.Write("tools/measure/Acceptance/Acceptance.csproj", ScorerAcceptance);
            Repo.Write(".gitignore", "bin/\nobj/\n");
            Repo.Commit("base");
            if (recordStart)
            {
                Start();
            }

            Directory.CreateDirectory(_scorerDir);
            File.WriteAllText(Path.Combine(_scorerDir, "features.json"), FeaturesJson("src/BikeRental.Domain/", passes: false));
            File.WriteAllText(Path.Combine(_scorerDir, "Directory.Build.props"), ScorerProps);
            var acceptance = Path.Combine(_scorerDir, "tools", "measure", "Acceptance");
            Directory.CreateDirectory(Path.Combine(acceptance, "bin"));
            File.WriteAllText(Path.Combine(acceptance, "Acceptance.csproj"), ScorerAcceptance);
            File.WriteAllText(Path.Combine(acceptance, "bin", "stale.dll"), "stale");

            Dotnet = new FakeProcessRunner(Respond);
        }

        public TempRepo Repo { get; } = new();

        public FakeProcessRunner Dotnet { get; }

        public StringWriter Output { get; } = new();

        public StringWriter Error { get; } = new();

        public Func<RecordedCall, ProcessResult> Build { get; set; } = _ => Ok(SampleLogs.BuildClean);

        public ProcessResult Tests { get; set; } = Ok(SampleLogs.TestAllPassed);

        public ProcessResult RegressionTests { get; set; } = Ok(SampleLogs.TestAllPassed);

        public Func<int, CriterionResult?> Acceptance { get; set; } = number => Result(number);

        /// <summary>Runs after a successful fake build has written its clean output (deps.json, assets, dlls) for the test projects.</summary>
        public Action<RecordedCall>? AfterBuild { get; set; }

        /// <summary>Runs inside the regression test call, where the run's src code executes in the work folder.</summary>
        public Action<RecordedCall>? DuringRegressionTests { get; set; }

        /// <summary>Runs inside the test call of the run's own tests.</summary>
        public Action<RecordedCall>? DuringOwnTests { get; set; }

        /// <summary>Runs inside the acceptance test call, before the result files are written.</summary>
        public Action<RecordedCall>? DuringAcceptance { get; set; }

        /// <summary>The Acceptance.csproj the acceptance step found in the work folder.</summary>
        public string? AcceptanceProjectSeen { get; private set; }

        public string Home => _home;

        public string MeasureFolder => Path.Combine(_home, ".bike-rental-measure");

        public string? WorkDir { get; private set; }

        public string? ResultsDir { get; private set; }

        internal static bool IsAcceptance(RecordedCall call) => call.Args[0] == "test" && call.Args[1] == "tools/measure/Acceptance";

        internal static string FeaturesJson(string allowedPath, bool passes)
        {
            var criteria = Enumerable.Range(1, 7).Select(i => $"Given criterion {i}, then it holds");
            var f2 = new { id = "F2", title = "Late fee for long rentals", acceptanceCriteria = criteria, allowedPaths = new[] { allowedPath, "tests/BikeRental.Tests/" }, passes };
            return JsonSerializer.Serialize(new { features = new[] { f2 } });
        }

        public int Run(string feature = "F2", int? seed = null, string? scorerRef = null)
        {
            var git = new GitClient(Repo.Path, new ProcessRunner());
            var command = new MeasureCommand(git, new DotnetSteps(Dotnet), new RunLog(_home, git), Output, Error);
            return command.Run(new MeasureCommandArgs(feature, Repo.Path, _scorerDir, "3c4d5e6", seed, scorerRef));
        }

        public void Start(bool force = false, string? at = null)
        {
            var git = new GitClient(Repo.Path, new ProcessRunner());
            new StartRun(git, new RunLog(_home, git), TextWriter.Null).Run(new StartCommand("F2", Repo.Path, at, force));
        }

        /// <summary>A measurement reached the log or the receipts folder (start events do not count).</summary>
        public bool MeasurementLogged()
        {
            var logFile = Path.Combine(MeasureFolder, "log.jsonl");
            return Directory.Exists(Path.Combine(MeasureFolder, "receipts"))
                || (File.Exists(logFile) && File.ReadAllText(logFile).Contains("\"kind\":\"measurement\"", StringComparison.Ordinal));
        }

        public Receipt SingleReceipt()
        {
            var files = Directory.GetFiles(Path.Combine(MeasureFolder, "receipts"));
            return Receipt.FromJson(File.ReadAllText(files.Single()));
        }

        public void Dispose()
        {
            Repo.Dispose();
            foreach (var dir in new[] { _scorerDir, _home })
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
        }

        // What a real build leaves for the scan of what the tests load: the acceptance project always, the base tests when they exist.
        private void WriteBuildOutput(RecordedCall call)
        {
            if (call.Args[1] == "tools/measure/Acceptance")
            {
                BuildOutput.WriteAcceptance(call.WorkingDirectory);
            }
            else if (File.Exists(Path.Combine(call.WorkingDirectory, BaseTestProject)))
            {
                BuildOutput.WriteBaseTests(call.WorkingDirectory);
            }

            AfterBuild?.Invoke(call);
        }

        private ProcessResult Respond(RecordedCall call)
        {
            WorkDir ??= call.WorkingDirectory;
            if (call.Args[0] == "build")
            {
                var built = Build(call);
                if (built.ExitCode == 0)
                {
                    WriteBuildOutput(call);
                }

                return built;
            }

            if (IsAcceptance(call))
            {
                DuringAcceptance?.Invoke(call);
                AcceptanceProjectSeen = File.ReadAllText(Path.Combine(call.WorkingDirectory, "tools", "measure", "Acceptance", "Acceptance.csproj"));
                ResultsDir = call.Env!["MEASURE_RESULTS_DIR"];
                foreach (var result in Enumerable.Range(1, 7).Select(Acceptance).OfType<CriterionResult>())
                {
                    File.WriteAllText(Path.Combine(ResultsDir, $"F2-AC{result.Number}.json"), JsonSerializer.Serialize(result, WebJson));
                }

                return Ok("Passed!\n");
            }

            // The regression step tests what it just built; the run's own tests (info only) build first.
            if (call.Args.Contains("--no-build"))
            {
                DuringRegressionTests?.Invoke(call);
                return RegressionTests;
            }

            DuringOwnTests?.Invoke(call);
            return Tests;
        }
    }
}

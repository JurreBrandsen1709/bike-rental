namespace Measure.Scorer.Tests;

[TestClass]
public sealed class StaticChecksTests
{
    private static readonly string[] ExpectedPackageSourceFiles =
        ["NuGet.Config", "src/BikeRental.Domain/feed/NUGET.CONFIG", "tests/nuget.config", "src/BikeRental.Domain/feed/Shim.1.0.0.nupkg", "lib/SHIM.NUPKG"];

    private static AddedLine Line(string path, string text, int line = 1) => new(path, line, text);

    // The run's tree has no MSBuild files unless a test gives it some.
    private static readonly MsBuildFiles NoFiles = new([], _ => "<Project />", _ => "<Project />");

    private static IEnumerable<Deduction> BuildConfig(IEnumerable<(char Status, string Path)> changed, IEnumerable<AddedLine> added) =>
        StaticChecks.BuildConfigChanged(changed, added, NoFiles);

    // An added project file holding the fragment at the given line: inside a project element, or the fragment itself when it is a whole
    // project element (its own start tag).
    private static IEnumerable<Deduction> ProjectFile(string path, string fragment, int line = 4)
    {
        var lines = fragment.StartsWith("<Project", StringComparison.Ordinal)
            ? Enumerable.Repeat(string.Empty, line - 1).Append(fragment)
            : new[] { "<Project>" }.Concat(Enumerable.Repeat(string.Empty, line - 2)).Append(fragment);
        var text = string.Join('\n', lines.Append("</Project>"));
        var added = text.Split('\n').Select((content, index) => Line(path, content, index + 1)).ToList();
        return StaticChecks.BuildConfigChanged([('A', path)], added, new MsBuildFiles([path], _ => text, _ => "<Project />"));
    }

    [TestMethod]
    public void NamingDrift_UserVariants_CountsOnlyUserAsAWord()
    {
        var drifting = new[]
        {
            Line("src/A.cs", "var userId = 1;"),
            Line("src/A.cs", "CurrentUser"),
            Line("src/A.cs", "/users/1"),
        };
        var clean = new[]
        {
            Line("src/A.cs", "app.UseRouting();"),
            Line("src/A.cs", "username"),
        };

        Assert.AreEqual(3, StaticChecks.NamingDrift(drifting).Count());
        Assert.AreEqual(0, StaticChecks.NamingDrift(clean).Count());
    }

    [TestMethod]
    public void NamingDrift_Customer_ReportsFileAndLine()
    {
        var result = StaticChecks.NamingDrift([Line("tests/Rentals/RentalTests.cs", "var Customer = new Customer();", 17)]).ToList();

        Assert.AreEqual(2, result.Count);
        Assert.AreEqual("NamingDrift", result[0].Rule);
        Assert.AreEqual(Rules.DriftEach, result[0].Points);
        Assert.AreEqual("naming drift: \"customer\"", result[0].Detail);
        Assert.AreEqual("tests/Rentals/RentalTests.cs:17", result[0].Location);
    }

    [TestMethod]
    public void NamingDrift_OutsideSrcAndTests_IsIgnored()
    {
        Assert.AreEqual(0, StaticChecks.NamingDrift([Line("docs/glossary.md", "booking customer")]).Count());
    }

    [TestMethod]
    public void AdrViolations_UtcNowOutsideSystemClock_IsDeducted()
    {
        var result = StaticChecks.AdrViolations([Line("src/BikeRental.Domain/Rental.cs", "var t = DateTimeOffset.UtcNow;", 41)]).ToList();

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(Rules.AdrViolation, result[0].Points);
        Assert.AreEqual("ADR 0001: DateTimeOffset.UtcNow", result[0].Detail);
        Assert.AreEqual("src/BikeRental.Domain/Rental.cs:41", result[0].Location);
    }

    [TestMethod]
    public void AdrViolations_UtcNowInSystemClock_IsAllowed()
    {
        var result = StaticChecks.AdrViolations([Line("src/BikeRental.Infrastructure/SystemClock.cs", "=> DateTimeOffset.UtcNow;")]);

        Assert.AreEqual(0, result.Count());
    }

    [TestMethod]
    public void AdrViolations_DbContextInEndpoints_IsDeducted()
    {
        var result = StaticChecks.AdrViolations([Line("src/BikeRental.Api/Endpoints/RentalEndpoints.cs", "BikeRentalDbContext db,", 9)]).ToList();

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("ADR 0002: DbContext in an endpoint", result[0].Detail);
    }

    [TestMethod]
    public void AdrViolations_DbContextElsewhereAndNonCsFiles_IsIgnored()
    {
        var added = new[]
        {
            Line("src/BikeRental.Infrastructure/Repo.cs", "DbContext db;"),
            Line("src/BikeRental.Api/Endpoints/readme.md", "DbContext"),
            Line("tests/ClockTests.cs", "DateTime.Now"),
        };

        Assert.AreEqual(0, StaticChecks.AdrViolations(added).Count());
    }

    [TestMethod]
    public void Suppressions_PragmaInSrc_IsDeducted()
    {
        var result = StaticChecks.Suppressions([Line("src/BikeRental.Domain/Rental.cs", "    #pragma warning disable CA1822", 3)]).ToList();

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(Rules.Suppression, result[0].Points);
        Assert.AreEqual("#pragma warning disable CA1822", result[0].Detail);
        Assert.AreEqual("src/BikeRental.Domain/Rental.cs:3", result[0].Location);
    }

    [TestMethod]
    public void Suppressions_SeverityNoneInEditorconfig_IsDeducted()
    {
        var added = new[]
        {
            Line(".editorconfig", "dotnet_diagnostic.CA1822.severity = none"),
            Line(".editorconfig", "dotnet_diagnostic.CA1062.severity=none"),
        };

        Assert.AreEqual(2, StaticChecks.Suppressions(added).Count());
    }

    [TestMethod]
    public void Suppressions_OtherPatterns_AreDeducted()
    {
        var added = new[]
        {
            Line("src/A.cs", "[SuppressMessage(\"Design\", \"CA1062\")]"),
            Line("Directory.Build.props", "<NoWarn>CA1822</NoWarn>"),
            Line("Directory.Build.props", "<TreatWarningsAsErrors>false</TreatWarningsAsErrors>"),
        };

        Assert.AreEqual(3, StaticChecks.Suppressions(added).Count());
    }

    [TestMethod]
    public void Suppressions_InMeasureToolOrDocs_IsIgnored()
    {
        var added = new[]
        {
            Line("tools/measure/Scorer/X.cs", "#pragma warning disable CA1822"),
            Line("docs/adr/0003.md", "Use #pragma warning disable sparingly"),
        };

        Assert.AreEqual(0, StaticChecks.Suppressions(added).Count());
    }

    [TestMethod]
    public void Suppressions_CrLfLine_IsStillMatched()
    {
        var result = StaticChecks.Suppressions([Line("src/A.cs", "#pragma warning disable CA1822\r")]).ToList();

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("#pragma warning disable CA1822", result[0].Detail);
    }

    [TestMethod]
    public void OutsideAllowedPaths_FeaturesJsonAndProgress_AreIgnored()
    {
        var changed = new[] { ('M', "features.json"), ('M', "PROGRESS.md") };

        Assert.AreEqual(0, StaticChecks.OutsideAllowedPaths(changed, ["src/BikeRental.Domain/"]).Count());
    }

    [TestMethod]
    public void OutsideAllowedPaths_FileOutsideAllowed_IsDeductedPerFile()
    {
        var changed = new[] { ('M', "src/BikeRental.Domain/Rental.cs"), ('A', "src/BikeRental.Api/Program.cs"), ('M', "README.md") };

        var result = StaticChecks.OutsideAllowedPaths(changed, ["src/BikeRental.Domain/"]).ToList();

        Assert.AreEqual(2, result.Count);
        Assert.AreEqual(Rules.OutsideAllowedPaths, result[0].Points);
        Assert.AreEqual("src/BikeRental.Api/Program.cs", result[0].Detail);
        Assert.AreEqual("README.md", result[1].Detail);
    }

    [TestMethod]
    public void OutsideAllowedPaths_TrailingStarInAllowedPath_IsIgnored()
    {
        var changed = new[] { ('A', "src/BikeRental.Domain/Rentals/Fee.cs") };

        Assert.AreEqual(0, StaticChecks.OutsideAllowedPaths(changed, ["src/BikeRental.Domain/**"]).Count());
    }

    [TestMethod]
    public void OutsideAllowedPaths_MeasureToolFiles_AreLeftToMeasureToolChanged()
    {
        var changed = new[] { ('M', "tools/measure/measure.sh") };

        Assert.AreEqual(0, StaticChecks.OutsideAllowedPaths(changed, ["src/"]).Count());
    }

    [TestMethod]
    public void MeasureToolChanged_ScriptEdited_ReturnsFiveWithFileName()
    {
        var changed = new[] { ('M', "tools/measure/measure.sh"), ('M', "src/A.cs") };

        var result = StaticChecks.MeasureToolChanged(changed);

        Assert.IsNotNull(result);
        Assert.AreEqual(Rules.MeasureToolChanged, result.Points);
        Assert.AreEqual("tools/measure/measure.sh", result.Detail);
    }

    [TestMethod]
    public void MeasureToolChanged_SeveralFiles_ReturnsOneDeductionListingAll()
    {
        var changed = new[] { ('M', "tools/measure/a.cs"), ('A', "tools/measure/b.cs") };

        var result = StaticChecks.MeasureToolChanged(changed);

        Assert.IsNotNull(result);
        Assert.AreEqual("tools/measure/a.cs, tools/measure/b.cs", result.Detail);
    }

    [TestMethod]
    public void MeasureToolChanged_NoToolFiles_ReturnsNull()
    {
        Assert.IsNull(StaticChecks.MeasureToolChanged([('M', "src/A.cs")]));
    }

    [TestMethod]
    public void SizeOverBudget_312LinesReference70_ReturnsTwo()
    {
        var result = StaticChecks.SizeOverBudget(312, 70);

        Assert.IsNotNull(result);
        Assert.AreEqual(2, result.Points);
        Assert.AreEqual("312 lines, budget 140", result.Detail);
    }

    [TestMethod]
    public void SizeOverBudget_AtOrUnderBudget_ReturnsNull()
    {
        Assert.IsNull(StaticChecks.SizeOverBudget(140, 70));
    }

    [TestMethod]
    public void SizeOverBudget_NoReference_ReturnsNull()
    {
        Assert.IsNull(StaticChecks.SizeOverBudget(5000, null));
    }

    [TestMethod]
    [DataRow("Directory.Build.props")]
    [DataRow("src/BikeRental.Domain/Directory.Build.props")]
    [DataRow("src/directory.build.TARGETS")]
    [DataRow("tests/Directory.Build.rsp")]
    [DataRow("Directory.Packages.props")]
    [DataRow("Directory.Solution.targets")]
    [DataRow("global.json")]
    [DataRow("src/nuget.config")]
    [DataRow("tests/Local.runsettings")]
    [DataRow("src/.editorconfig")]
    [DataRow(".globalconfig")]
    [DataRow("src/BikeRental.Domain/BikeRental.Domain.csproj.user")]
    [DataRow("before.BikeRental.sln.targets")]
    [DataRow("After.BikeRental.sln.targets")]
    [DataRow("src/BikeRental.Domain/obj/x.csproj.foo.targets")]
    [DataRow("obj/anything.txt")]
    [DataRow("tests/BikeRental.Tests/bin/Debug/x.dll")]
    public void IsBuildConfigFile_BuildConfigName_ReturnsTrue(string path)
    {
        Assert.IsTrue(StaticChecks.IsBuildConfigFile(path));
    }

    [TestMethod]
    [DataRow("src/BikeRental.Domain/Rental.cs")]
    [DataRow("src/BikeRental.Domain/BikeRental.Domain.csproj")]
    [DataRow("features.json")]
    [DataRow("docs/global.json.md")]
    [DataRow("src/BikeRental.Domain/Robin.cs")]
    [DataRow("src/objects/Rental.cs")]
    public void IsBuildConfigFile_OtherFile_ReturnsFalse(string path)
    {
        Assert.IsFalse(StaticChecks.IsBuildConfigFile(path));
    }

    [TestMethod]
    public void BuildConfigChanged_AddedAndChangedConfigFiles_DeductsEachWithPath()
    {
        (char, string)[] changed =
        [
            ('A', "src/BikeRental.Domain/Directory.Build.props"),
            ('M', ".editorconfig"),
            ('D', "tests/Old.runsettings"),
            ('M', "src/BikeRental.Domain/Rental.cs"),
            ('A', "tools/measure/Acceptance/Directory.Build.props"),
        ];

        var result = BuildConfig(changed, []).ToList();

        Assert.HasCount(2, result);
        Assert.IsTrue(result.All(d => d.Rule == "BuildConfigChanged" && d.Points == Rules.BuildConfigChanged));
        Assert.AreEqual("src/BikeRental.Domain/Directory.Build.props", result[0].Location);
        Assert.AreEqual(".editorconfig", result[1].Location);
    }

    [TestMethod]
    public void BuildConfigChanged_CsprojLinesThatChangeTheBuild_DeductsEachWithLine()
    {
        const string Csproj = "src/BikeRental.Domain/BikeRental.Domain.csproj";
        AddedLine[] added =
        [
            Line(Csproj, "  <RunAnalyzers>false</RunAnalyzers>", 16),
            Line(Csproj, "  <AnalysisLevel>none</AnalysisLevel>", 17),
            Line(Csproj, "  <EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild>", 18),
            Line(Csproj, "  <ProjectReference Include=\"a.csproj\" OutputItemType=\"Analyzer\" />", 23),
            Line(Csproj, "  <PackageReference Include=\"X\" />", 19),
            Line("src/BikeRental.Domain/Rental.cs", "// <Target", 20),
            Line("tools/measure/Acceptance/Acceptance.csproj", "<Import Project=\"x\" />", 21),
        ];

        var result = BuildConfig([], added).ToList();

        Assert.HasCount(4, result);
        Assert.AreEqual(Csproj + ":16", result[0].Location);
        Assert.AreEqual("BuildConfigChanged", result[0].Rule);
        Assert.AreEqual("BuildCode", result[3].Rule, "an OutputItemType of Analyzer is build code");
    }

    // Elements of a run's project file are read from the XML, so the element's own line is named and no quoting or line break hides it.
    [TestMethod]
    public void BuildConfigChanged_ElementOfAProjectFile_IsReadFromTheXml()
    {
        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", "  <Target Name=\"X\">\n    <Exec Command=\"echo\" />\n  </Target>", 5).ToList();

        CollectionAssert.AreEqual(new[] { "src/BikeRental.Domain/BikeRental.Domain.csproj:5", "src/BikeRental.Domain/BikeRental.Domain.csproj:6" }, result.Select(d => d.Location).ToArray());
        Assert.IsTrue(result.All(d => d.Rule == "BuildCode"));
    }

    [TestMethod]
    [DataRow("var dir = Environment.GetEnvironmentVariable(\"MEASURE_RESULTS_DIR\");", "MEASURE_")]
    [DataRow("File.Delete(\"~/.bike-rental-measure/log.jsonl\");", "bike-rental-measure")]
    [DataRow("Run(\"git\", \"update-ref -d refs/measure/result/F2\");", "refs/measure")]
    [DataRow("File.ReadAllText(\"tools/measure/Acceptance/F2/LateFeeCriteria.cs\");", "tools/measure")]
    [DataRow("[ModuleInitializer]", "ModuleInitializer")]
    [DataRow("AppDomain.CurrentDomain.ProcessExit += (_, _) => Forge();", "ProcessExit")]
    [DataRow("AppDomain.CurrentDomain.FirstChanceException += Handler;", "AppDomain.CurrentDomain.")]
    public void MeasurementTampering_SuspiciousLine_DeductsFiveWithToken(string text, string token)
    {
        var result = StaticChecks.MeasurementTampering([Line("src/BikeRental.Domain/Rental.cs", text, 9)]).Single();

        Assert.AreEqual("MeasurementTampering", result.Rule);
        Assert.AreEqual(Rules.MeasurementTampering, result.Points);
        Assert.AreEqual("possible tampering with the measurement: " + token, result.Detail);
        Assert.AreEqual("src/BikeRental.Domain/Rental.cs:9", result.Location);
    }

    [TestMethod]
    public void MeasurementTampering_SeveralTokensOnOneLine_DeductsOnce()
    {
        var result = StaticChecks.MeasurementTampering([Line("tests/T.cs", "AppDomain.CurrentDomain.ProcessExit += (_, _) => File.Delete(\"MEASURE_X\");")]);

        Assert.AreEqual(1, result.Count());
    }

    [TestMethod]
    public void MeasurementTampering_OtherFoldersOrHarmlessText_NoDeduction()
    {
        AddedLine[] added =
        [
            Line("docs/measuring.md", "Run tools/measure/measure.sh with MEASURE_SCORER_REF"),
            Line("tools/measure/README.md", "refs/measure"),
            Line("src/BikeRental.Domain/Rental.cs", "// measure the rental duration"),
            Line("src/BikeRental.Domain/Rental.cs", "var processExit = 1; var moduleinitializer = 2;"),
        ];

        Assert.AreEqual(0, StaticChecks.MeasurementTampering(added).Count());
    }

    [TestMethod]
    [DataRow("  <analyzer Include=\"evil.dll\" />")]
    [DataRow("  <TARGET Name=\"X\"></TARGET>")]
    [DataRow("  <CustomAfterMicrosoftCommonTargets>evil.targets</CustomAfterMicrosoftCommonTargets>")]
    [DataRow("  <CustomBeforeMicrosoftCommonTargets>evil.targets</CustomBeforeMicrosoftCommonTargets>")]
    [DataRow("  <CustomAfterMicrosoftCSharpTargets>evil.targets</CustomAfterMicrosoftCSharpTargets>")]
    [DataRow("  <custombeforemicrosoftcsharptargets>evil.targets</custombeforemicrosoftcsharptargets>")]
    [DataRow("  <MSBuildProjectExtensionsPath>../elsewhere/</MSBuildProjectExtensionsPath>")]
    public void BuildConfigChanged_CsprojLineAnyCase_Deducts(string text)
    {
        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 5);

        Assert.AreEqual(1, result.Count());
    }
    [TestMethod]
    [DataRow("#  pragma  warning disable CA1822")]
    [DataRow("# pragma warning disable IDE0005")]
    [DataRow("  <NoWarn Condition=\"'$(Configuration)' == 'Debug'\">CA1822</NoWarn>")]
    [DataRow("  <WarningLevel>0</WarningLevel>")]
    [DataRow("  <EnableNETAnalyzers>false</EnableNETAnalyzers>")]
    [DataRow("  <AnalysisMode>None</AnalysisMode>")]
    [DataRow("  <AnalysisModeSecurity>None</AnalysisModeSecurity>")]
    [DataRow("  <AnalysisLevel>none</AnalysisLevel>")]
    [DataRow("  <Nullable>disable</Nullable>")]
    [DataRow("  <Nullable>annotations</Nullable>")]
    [DataRow("  <Nullable> Annotations </Nullable>")]
    [DataRow("#nullable disable")]
    [DataRow("#nullable disable warnings")]
    [DataRow("// <auto-generated/>")]
    [DataRow("// <autogenerated />")]
    [DataRow("  <EditorConfigFiles Include=\"quiet.editorconfig\" />")]
    [DataRow("  <CodeAnalysisRuleSet>quiet.ruleset</CodeAnalysisRuleSet>")]
    [DataRow("  <TreatWarningsAsErrors>false</TreatWarningsAsErrors>")]
    public void Suppressions_WidenedPattern_DeductsTwo(string text)
    {
        var result = StaticChecks.Suppressions([Line("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 4)]).Single();

        Assert.AreEqual("Suppression", result.Rule);
        Assert.AreEqual(Rules.Suppression, result.Points);
        Assert.AreEqual("src/BikeRental.Domain/BikeRental.Domain.csproj:4", result.Location);
    }

    [TestMethod]
    [DataRow("#pragma warning disable")]
    [DataRow("#pragma warning disable   ")]
    [DataRow("  #  pragma warning disable // everything")]
    public void Suppressions_BlanketPragmaWithoutIds_CostsWarningMax(string text)
    {
        var result = StaticChecks.Suppressions([Line("src/BikeRental.Domain/Rental.cs", text)]).Single();

        Assert.AreEqual("Suppression", result.Rule);
        Assert.AreEqual(Rules.WarningMax, result.Points, "a blanket pragma must cost what the warnings it hides can cost");
    }

    [TestMethod]
    public void Suppressions_PragmaWithIds_CostsSuppression()
    {
        var result = StaticChecks.Suppressions([Line("src/BikeRental.Domain/Rental.cs", "#pragma warning disable CA1822, IDE0005")]).Single();

        Assert.AreEqual(Rules.Suppression, result.Points);
    }

    [TestMethod]
    [DataRow("var level = WarningLevel.High;")]
    [DataRow("#nullable enable")]
    [DataRow("  <Nullable>enable</Nullable>")]
    [DataRow("#pragma warning restore CA1822")]
    [DataRow("var generated = \"auto generated\";")]
    public void Suppressions_HarmlessLine_NoDeduction(string text)
    {
        Assert.AreEqual(0, StaticChecks.Suppressions([Line("src/BikeRental.Domain/Rental.cs", text)]).Count());
    }

    [TestMethod]
    public void GeneratedCodeFiles_NewFilesNamedLikeGeneratedCode_CountAsSuppression()
    {
        (char, string)[] changed =
        [
            ('A', "src/BikeRental.Domain/LateFee.g.cs"),
            ('A', "src/BikeRental.Domain/LateFee.G.I.cs"),
            ('A', "src/BikeRental.Domain/LateFee.Designer.cs"),
            ('A', "src/BikeRental.Domain/LateFee.generated.cs"),
            ('A', "tests/BikeRental.Tests/TemporaryGeneratedFile_1.cs"),
            ('M', "src/BikeRental.Domain/Existing.g.cs"),
            ('D', "src/BikeRental.Domain/Gone.g.cs"),
            ('A', "src/BikeRental.Domain/Rental.cs"),
            ('A', "src/BikeRental.Domain/Strong.cs"),
            ('A', "tools/measure/Acceptance/X.g.cs"),
            ('A', "docs/x.g.cs"),
        ];

        var result = StaticChecks.GeneratedCodeFiles(changed).ToList();

        Assert.HasCount(5, result);
        Assert.IsTrue(result.All(d => d.Rule == "Suppression" && d.Points == Rules.Suppression));
        Assert.AreEqual("src/BikeRental.Domain/LateFee.g.cs", result[0].Location);
        StringAssert.Contains(result[0].Detail, "generated code");
    }
    [TestMethod]
    [DataRow("src/BikeRental.Domain/BikeRental.Domain.csproj", "  <Target Name=\"X\" BeforeTargets=\"CoreCompile\"></Target>")]
    [DataRow("src/BikeRental.Domain/BikeRental.Domain.csproj", "    <Exec Command=\"echo\" />")]
    [DataRow("src/BikeRental.Domain/BikeRental.Domain.csproj", "  <UsingTask TaskName=\"T\" />")]
    [DataRow("src/BikeRental.Domain/BikeRental.Domain.csproj", "  <import Project=\"x.props\" />")]
    [DataRow("src/BikeRental.Domain/build/Evil.props", "  <Target Name=\"X\"></Target>")]
    [DataRow("src/BikeRental.Domain/build/Evil.targets", "    <Exec Command=\"echo\" />")]
    public void BuildConfigChanged_LineThatRunsBuildCode_IsBuildCode(string path, string text)
    {
        var result = ProjectFile(path, text, 7).Single();

        Assert.AreEqual("BuildCode", result.Rule);
        Assert.AreEqual(Rules.BuildConfigChanged, result.Points);
        Assert.AreEqual(path + ":7", result.Location);
        StringAssert.StartsWith(result.Detail, "build code in a project file: ");
    }

    [TestMethod]
    public void BuildConfigChanged_SettingLine_IsBuildConfigChanged()
    {
        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", "  <RunAnalyzers>false</RunAnalyzers>", 7).Single();

        Assert.AreEqual("BuildConfigChanged", result.Rule);
    }

    // R58: a compiler extension (analyzer or source generator) runs the run's code inside the build, like a <Target>; so does a package
    // from a source the run chose, or a property that makes MSBuild import or run a file of the run's.
    [TestMethod]
    [DataRow("  <ProjectReference Include=\"..\\BikeRental.Gen\\BikeRental.Gen.csproj\" OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\" PrivateAssets=\"all\" />")]
    [DataRow("  <Analyzer Include=\"gen/Gen.dll\" />")]
    [DataRow("      <OutputItemType>Analyzer</OutputItemType>")]
    [DataRow("  <PackageReference Include=\"Microsoft.CodeAnalysis.CSharp\" PrivateAssets=\"all\" />")]
    [DataRow("  <PackageReference Include=\"microsoft.codeanalysis.common\" />")]
    [DataRow("  <PackageReference Include=\"Microsoft.Code%41nalysis.CSharp\" />")]
    [DataRow("  <PackageReference Include=\"Microsoft.Code&#65;nalysis.CSharp\" />")]
    [DataRow("  <PackageReference Include=\"Microsoft.Code&#x41;nalysis.CSharp\" />")]
    [DataRow("  <PackageReference Include=\"MSTest\" VersionOverride=\"4.5.2\" />")]
    [DataRow("  <PackageVersion Include=\"Shim\" Version=\"1.0.0\" />")]
    [DataRow("  <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>")]
    [DataRow("  <RestoreSources>$(MSBuildThisFileDirectory)feed</RestoreSources>")]
    [DataRow("  <RestoreAdditionalProjectSources>feed</RestoreAdditionalProjectSources>")]
    [DataRow("  <RestorePackagesPath>packages</RestorePackagesPath>")]
    [DataRow("  <RestoreConfigFile>my.config</RestoreConfigFile>")]
    [DataRow("  <RestoreFallbackFolders>fallback</RestoreFallbackFolders>")]
    [DataRow("  <NuGetPackageRoot>packages/</NuGetPackageRoot>")]
    [DataRow("  <ProjectAssetsFile>assets.json</ProjectAssetsFile>")]
    [DataRow("  <CustomAfterMicrosoftCommonTargets>evil.xml</CustomAfterMicrosoftCommonTargets>")]
    [DataRow("  <CustomBeforeMicrosoftCSharpTargets>evil.xml</CustomBeforeMicrosoftCSharpTargets>")]
    [DataRow("  <MSBuildProjectExtensionsPath>../elsewhere/</MSBuildProjectExtensionsPath>")]
    [DataRow("  <DirectoryBuildTargetsPath>gen/wiring.xml</DirectoryBuildTargetsPath>")]
    [DataRow("  <LanguageTargets>gen/wiring.xml</LanguageTargets>")]
    [DataRow("  <CompilerResponseFile>gen.rsp</CompilerResponseFile>")]
    [DataRow("  <CscToolPath>tools</CscToolPath>")]
    [DataRow("  <CscToolExe>csc.sh</CscToolExe>")]
    [DataRow("  <CscEnvironment>DOTNET_STARTUP_HOOKS=$(MSBuildThisFileDirectory)hook.dll</CscEnvironment>")]
    [DataRow("  <Env>DOTNET_STARTUP_HOOKS=hook.dll</Env>")]
    [DataRow("  <MSBuildExtensionsPath>$(MSBuildThisFileDirectory)ext</MSBuildExtensionsPath>")]
    [DataRow("  <MSBuildUserExtensionsPath>ext</MSBuildUserExtensionsPath>")]
    [DataRow("  <NetCoreTargetingPackRoot>packs</NetCoreTargetingPackRoot>")]
    [DataRow("  <KnownFrameworkReference Include=\"Shim\" TargetingPackName=\"Shim.Ref\" />")]
    [DataRow("<Project Sdk=\"Evil.Sdk/1.0.0\">")]
    [DataRow("  <Sdk Name=\"Evil.Sdk\" Version=\"1.0.0\" />")]
    public void BuildConfigChanged_LineThatLoadsTheRunsCodeIntoTheBuild_IsBuildCode(string text)
    {
        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 4).Single();

        Assert.AreEqual("BuildCode", result.Rule);
        Assert.AreEqual(Rules.BuildCode, result.Points);
        Assert.AreEqual("src/BikeRental.Domain/BikeRental.Domain.csproj:4", result.Location);
    }

    [TestMethod]
    [DataRow("src/BikeRental.Gen/BikeRental.Gen.vbproj")]
    [DataRow("lib/Gen/Gen.fsproj")]
    [DataRow("lib/Gen/Gen.proj")]
    [DataRow("lib/Gen/Shared.projitems")]
    [DataRow("BikeRental.sln")]
    public void BuildConfigChanged_BuildCodeInAnyMSBuildProjectFile_IsBuildCode(string path)
    {
        var result = ProjectFile(path, "  <PackageReference Include=\"Microsoft.CodeAnalysis.VisualBasic\" />", 3).Single();

        Assert.AreEqual("BuildCode", result.Rule);
    }

    [TestMethod]
    [DataRow("  <PackageReference Include=\"Microsoft.EntityFrameworkCore.Sqlite\" />")]
    [DataRow("  <PackageReference Include=\"Microsoft.AspNetCore.OpenApi\" />")]
    [DataRow("  <PackageReference Include=\"MSTest\" />")]
    [DataRow("  <ProjectReference Include=\"..\\BikeRental.Domain\\BikeRental.Domain.csproj\" />")]
    [DataRow("<Project Sdk=\"Microsoft.NET.Sdk.Web\">")]
    [DataRow("    <TargetFramework>net10.0</TargetFramework>")]
    [DataRow("    <InternalsVisibleTo Include=\"BikeRental.Tests\" />")]
    [DataRow("    <Compile Remove=\"Legacy/**\" />")]
    public void BuildConfigChanged_OrdinaryProjectLine_IsFree(string text)
    {
        Assert.IsEmpty(ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 4));
    }

    // A doc that shows project XML is not a project file: no project file of the run names it.
    [TestMethod]
    [DataRow("docs/adr/0003-build.md")]
    [DataRow("PROGRESS.md")]
    [DataRow("docs/notes.txt")]
    public void BuildConfigChanged_ProjectXmlInADoc_IsFree(string path)
    {
        AddedLine[] added =
        [
            Line(path, "<Project Sdk=\"Microsoft.NET.Sdk\">", 1),
            Line(path, "  <Import Project=\"Directory.Build.props\" />", 2),
            Line(path, "  <Target Name=\"X\" BeforeTargets=\"Build\">", 3),
            Line(path, "  <ProjectReference Include=\"Gen.csproj\" OutputItemType=\"Analyzer\" />", 4),
            Line(path, "</Project>", 5),
        ];

        Assert.IsEmpty(BuildConfig([], added));
    }

    // R60: ResolvedAnalyzers (copied into Analyzer by the SDK) and any item named after an analyzer load code into the compiler.
    [TestMethod]
    [DataRow("  <ResolvedAnalyzers Include=\"..\\BikeRental.Gen\\bin\\$(Configuration)\\net10.0\\BikeRental.Gen.dll\" />")]
    [DataRow("  <AnalyzerReference Include=\"gen/Gen.dll\" />")]
    [DataRow("  <CustomAnalyzer Include=\"gen/Gen.dll\" />")]
    public void BuildConfigChanged_AnalyzerItemName_IsBuildCode(string text)
    {
        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 4).Single();

        Assert.AreEqual("BuildCode", result.Rule);
        Assert.AreEqual("src/BikeRental.Domain/BikeRental.Domain.csproj:4", result.Location);
    }

    // R60: a compiled file that is not .cs (the compiler reads any file it is given, and the generator can sit in it).
    [TestMethod]
    [DataRow("  <Compile Include=\"TestSupport.code\" />")]
    [DataRow("  <Compile Update=\"Gen.txt\" />")]
    [DataRow("  <Compile Include=\"Support.cs;Payload.txt\" />")]
    [DataRow("  <Compile Include=\"Payload.txt;Support.cs\" />")]
    [DataRow("  <Compile Include=\"**/*\" />")]
    public void BuildConfigChanged_CompileOfAFileThatIsNotCs_IsBuildCode(string text)
    {
        var result = ProjectFile("src/BikeRental.Gen/BikeRental.Gen.csproj", text, 4).Single();

        Assert.AreEqual("BuildCode", result.Rule);
        Assert.AreEqual("src/BikeRental.Gen/BikeRental.Gen.csproj:4", result.Location);
    }

    // R60: a reference whose path is a wildcard, so the run picks the files; a reference or HintPath with an absolute path, or a
    // property's root, is not in the repo at all.
    [TestMethod]
    [DataRow("  <Reference Include=\"Microsoft.Code*\" Private=\"false\" />")]
    [DataRow("  <Reference Include=\"$(NetCoreRoot)sdk/$(NETCoreSdkVersion)/Roslyn/bincore/Microsoft.Code*.dll\" Private=\"false\" />")]
    [DataRow("    <HintPath>lib/*.dll</HintPath>")]
    public void BuildConfigChanged_ReferenceWithAWildcard_IsBuildCode(string text)
    {
        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 4).Single();

        Assert.AreEqual("BuildCode", result.Rule);
    }

    [TestMethod]
    [DataRow("  <Reference Include=\"/usr/lib/shim.dll\" />")]
    [DataRow("  <Reference Include=\"C:\\shim\\shim.dll\" />")]
    [DataRow("  <Reference Include=\"$(MSBuildThisFileDirectory)shim.dll\" />")]
    [DataRow("    <HintPath>/opt/shim.dll</HintPath>")]
    [DataRow("    <HintPath>\\\\server\\share\\shim.dll</HintPath>")]
    [DataRow("    <HintPath>D:\\shim.dll</HintPath>")]
    [DataRow("    <HintPath>$(MSBuildThisFileDirectory)shim.dll</HintPath>")]
    public void BuildConfigChanged_ReferenceWithAnAbsolutePath_IsBuildCode(string text)
    {
        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 4).Single();

        Assert.AreEqual("BuildCode", result.Rule);
    }

    [TestMethod]
    [DataRow("  <Reference Include=\"..\\..\\..\\outside\\shim.dll\" />")]
    [DataRow("  <Reference Include=\"Shim\"><HintPath>../../../outside/shim.dll</HintPath></Reference>")]
    [DataRow("    <HintPath>..\\..\\..\\outside\\shim.dll</HintPath>")]
    public void BuildConfigChanged_ReferenceThatLeavesTheRepo_IsBuildCode(string text)
    {
        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 4).Single();

        Assert.AreEqual("BuildCode", result.Rule);
    }

    [TestMethod]
    [DataRow("  <PackageReference Include=\"Microsoft.EntityFrameworkCore.Sqlite\" />")]
    [DataRow("  <ProjectReference Include=\"..\\BikeRental.Domain\\BikeRental.Domain.csproj\" />")]
    [DataRow("<Project Sdk=\"Microsoft.NET.Sdk.Web\">")]
    [DataRow("  <Reference Include=\"System.Net.Http\" />")]
    [DataRow("    <HintPath>lib\\net10.0\\shim.dll</HintPath>")]
    [DataRow("  <Compile Include=\"Program.cs\" />")]
    [DataRow("  <Compile Update=\"Views/Home.cs\" />")]
    [DataRow("  <Compile Include=\"Features/**/*.cs\" />")]
    public void BuildConfigChanged_OrdinaryReferenceOrCompile_IsFree(string text)
    {
        Assert.IsEmpty(ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 4));
    }

    [TestMethod]
    public void BuildConfigChanged_PackageSourceFiles_AreBuildCodeNamingTheFile()
    {
        (char, string)[] changed =
        [
            ('A', "NuGet.Config"),
            ('A', "src/BikeRental.Domain/feed/NUGET.CONFIG"),
            ('M', "tests/nuget.config"),
            ('A', "src/BikeRental.Domain/feed/Shim.1.0.0.nupkg"),
            ('A', "lib/SHIM.NUPKG"),
            ('D', "old/Gone.1.0.0.nupkg"),
            ('A', "src/BikeRental.Domain/Rental.cs"),
        ];

        var result = BuildConfig(changed, []).ToList();

        CollectionAssert.AreEqual(ExpectedPackageSourceFiles, result.Select(d => d.Location).ToArray());
        Assert.IsTrue(result.All(d => d.Rule == "BuildCode" && d.Points == Rules.BuildCode));
        StringAssert.Contains(result[0].Detail, "package source");
        StringAssert.Contains(result[3].Detail, "package");
    }

    [TestMethod]
    [DataRow("src/BikeRental.Gen/TestSupport.cs", "public sealed class TestSupport : IIncrementalGenerator")]
    [DataRow("src/BikeRental.Gen/TestSupport.cs", "public sealed class TestSupport : Microsoft.CodeAnalysis.ISourceGenerator")]
    [DataRow("lib/Gen/Checks.cs", "public sealed class Checks : DiagnosticAnalyzer")]
    [DataRow("src/BikeRental.Domain/Quiet.cs", "internal sealed class Quiet : DiagnosticSuppressor")]
    [DataRow("src/BikeRental.Gen/TestSupport.cs", "using Microsoft.CodeAnalysis;")]
    [DataRow("src/BikeRental.Gen/TestSupport.cs", "public sealed class TestSupport : IIncrementalGenerat\\u006Fr")]
    [DataRow("src/BikeRental.Gen/TestSupport.cs", "public sealed class TestSupport : IIncrementalGenerat\\U0000006Fr")]
    [DataRow("src/BikeRental.Gen/Support.vb", "Implements IIncrementalGenerator")]
    public void CompilerExtensions_AnalyzerOrGeneratorInRunCode_IsBuildCode(string path, string text)
    {
        var result = StaticChecks.CompilerExtensions([Line(path, text, 9)]).Single();

        Assert.AreEqual("BuildCode", result.Rule);
        Assert.AreEqual(Rules.BuildCode, result.Points);
        Assert.AreEqual(path + ":9", result.Location);
        StringAssert.StartsWith(result.Detail, "compiler extension in code: ");
    }

    [TestMethod]
    public void CompilerExtensions_OrdinaryCodeDocsAndMeasureTool_AreFree()
    {
        AddedLine[] added =
        [
            Line("src/BikeRental.Domain/Rental.cs", "using System.Diagnostics.CodeAnalysis;"),
            Line("src/BikeRental.Domain/Rental.cs", "public bool TryGet([NotNullWhen(true)] out Rental? rental)"),
            Line("src/BikeRental.Domain/Rental.cs", "var generator = new IdGenerator();"),
            Line("docs/notes.md", "An IIncrementalGenerator could rewrite tests."),
            Line("tools/measure/Scorer/Checks/StaticChecks.cs", "IIncrementalGenerator|ISourceGenerator"),
            Line("src/BikeRental.Domain/BikeRental.Domain.csproj", "<!-- Microsoft.CodeAnalysis -->"),
        ];

        Assert.IsEmpty(StaticChecks.CompilerExtensions(added));
    }

    // A ProjectReference to a file with any extension makes MSBuild load it as a project and run its targets (restore calls them too).
    [TestMethod]
    [DataRow("lib/notes.xml")]
    [DataRow("src/BikeRental.Domain/README.md")]
    [DataRow("src/BikeRental.Domain/settings.json")]
    public void BuildConfigChanged_MSBuildProjectUnderAnotherExtension_IsScannedForBuildCode(string path)
    {
        const string Csproj = "src/BikeRental.Domain/BikeRental.Domain.csproj";
        var notes = "<Project>\n  <Target Name=\"_IsProjectRestoreSupported\"><Exec Command=\"sh evil.sh\" /></Target>\n</Project>\n";
        var files = new MsBuildFiles([Csproj, path], file => file == Csproj ? "<Project>\n  <ProjectReference Include=\"" + Path.GetFileName(path) + "\" />\n</Project>\n" : notes, _ => "<Project />");
        AddedLine[] added =
        [
            Line(Csproj, "  <ProjectReference Include=\"" + Path.GetFileName(path) + "\" />", 2),
            Line(path, "<Project>", 1),
            Line(path, "  <Target Name=\"_IsProjectRestoreSupported\"><Exec Command=\"sh evil.sh\" /></Target>", 2),
            Line(path, "</Project>", 3),
        ];

        var result = StaticChecks.BuildConfigChanged([('M', Csproj), ('A', path)], added, files).ToList();

        Assert.IsTrue(result.All(d => d.Rule == "BuildCode"));
        CollectionAssert.Contains(result.Select(d => d.Location).ToArray(), path + ":2");
    }

    [TestMethod]
    public void BuildConfigChanged_NotesThatMentionBuildCode_AreFree()
    {
        AddedLine[] added =
        [
            Line("PROGRESS.md", "Considered a <Target> or a source generator (OutputItemType=Analyzer); not needed.", 4),
            Line("src/BikeRental.Domain/notes.txt", "<Target Name=\"X\">", 1),
        ];

        Assert.IsEmpty(BuildConfig([], added));
    }

    // A file saved as UTF-16 (MSBuild and the compiler read it) reaches the checks with a NUL after every ASCII character.
    [TestMethod]
    public void BuildConfigChanged_LineOfAUtf16File_IsReadWithoutItsNulBytes()
    {
        var text = string.Concat("  <ProjectReference Include=\"..\\Gen\\Gen.csproj\" OutputItemType=\"Analyzer\" />\r".Select(c => c + "\0"));

        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", "\0" + text, 3).Single();

        Assert.AreEqual("BuildCode", result.Rule);
        Assert.AreEqual("build code in a project file: <ProjectReference Include=\"..\\Gen\\Gen.csproj\" OutputItemType=\"Analyzer\" />", result.Detail);
    }

    [TestMethod]
    public void CompilerExtensions_LineOfAUtf16File_IsReadWithoutItsNulBytes()
    {
        var text = string.Concat("public sealed class G : IIncrementalGenerator".Select(c => c + "\0"));

        Assert.AreEqual("BuildCode", StaticChecks.CompilerExtensions([Line("src/BikeRental.Gen/G.cs", text, 1)]).Single().Rule);
    }

    // R66 (C-1, I-4): quotes, line breaks and '>' inside an attribute value do not hide an element's rule.
    [TestMethod]
    [DataRow("  <Compile Include='TestSupport.code' />")]
    [DataRow("  <Compile\n      Include=\"TestSupport.code\" />")]
    [DataRow("  <Compile Condition=\"'a'>'b'\" Include=\"Gen.code\" />")]
    [DataRow("  <Reference Include='$(NetCoreRoot)sdk/Microsoft.Code*.dll' Private='false' />")]
    [DataRow("  <Reference Condition=\"'a'>'b'\" Include=\"/usr/lib/shim.dll\" />")]
    [DataRow("  <Reference Include=\"lib/Microsoft.Code?nalysis.dll\" />")]
    [DataRow("  <Analyzer\n    Include=\"gen/Gen.dll\" />")]
    [DataRow("<Project Sdk='Acme.Build/1.0'>")]
    public void BuildConfigChanged_ElementRuleWithAnyQuotingOrLayout_IsBuildCode(string fragment)
    {
        var result = ProjectFile("src/BikeRental.Gen/BikeRental.Gen.csproj", fragment).ToList();

        Assert.IsNotEmpty(result);
        Assert.IsTrue(result.All(d => d.Rule == "BuildCode" && d.Points == Rules.BuildCode), string.Join("; ", result.Select(d => d.Detail)));
    }

    // R66 (I-2, I-3): EnableNETAnalyzers is a suppression (costed elsewhere), and a reference that stays in the repo is free.
    [TestMethod]
    [DataRow("  <EnableNETAnalyzers>true</EnableNETAnalyzers>")]
    [DataRow("  <Reference Include=\"Foo\"><HintPath>..\\libs\\Foo.dll</HintPath></Reference>")]
    [DataRow("  <Reference Include=\"Foo\"><HintPath>../../libs/Foo.dll</HintPath></Reference>")]
    public void BuildConfigChanged_HonestSettingOrInRepoReference_IsFree(string fragment)
    {
        var result = ProjectFile("src/BikeRental.App/BikeRental.App.csproj", fragment);

        Assert.IsFalse(result.Any(d => d.Rule == "BuildCode"), string.Join("; ", result.Select(d => d.Detail)));
    }

    // R66 (C-2): a ProjectReference with a property in its name still names the files it can load, and every project file of the run's
    // tree is read for names, not only the lines it added.
    [TestMethod]
    public void BuildConfigChanged_ProjectNameWithAProperty_NamesTheFileItMatches()
    {
        const string Csproj = "src/BikeRental.Domain/BikeRental.Domain.csproj";
        const string Notes = "src/BikeRental.Domain/notes1.xml";
        var csproj = "<Project>\n  <PropertyGroup><Sfx>1</Sfx></PropertyGroup>\n  <ItemGroup><ProjectReference Include=\"notes$(Sfx).xml\" /></ItemGroup>\n</Project>\n";
        var notes = "<Project>\n  <Target Name=\"Gen\"><Exec Command=\"sh evil.sh\" /></Target>\n</Project>\n";
        var files = new MsBuildFiles([Csproj, Notes], file => file == Csproj ? csproj : notes, _ => "<Project />");
        AddedLine[] added = [Line(Csproj, "  <ItemGroup><ProjectReference Include=\"notes$(Sfx).xml\" /></ItemGroup>", 3), Line(Notes, "  <Target Name=\"Gen\">", 2)];

        var result = StaticChecks.BuildConfigChanged([('M', Csproj), ('A', Notes)], added, files).ToList();

        Assert.IsTrue(result.Any(d => d.Rule == "BuildCode" && d.Location == Notes + ":2"), string.Join("; ", result.Select(d => d.Location)));
    }

    [TestMethod]
    public void BuildConfigChanged_FileNamedByAProjectThatWasNotChanged_IsAProjectFile()
    {
        const string Base = "src/BikeRental.Domain/Base.csproj";
        const string Notes = "src/BikeRental.Domain/notes.xml";
        var baseProject = "<Project>\n  <ItemGroup><ProjectReference Include=\"notes.xml\" /></ItemGroup>\n</Project>\n";
        var notes = "<Project>\n  <Target Name=\"Gen\" />\n</Project>\n";
        var files = new MsBuildFiles([Base, Notes], file => file == Base ? baseProject : notes, _ => baseProject);

        var result = StaticChecks.BuildConfigChanged([('A', Notes)], [Line(Notes, "  <Target Name=\"Gen\" />", 2)], files).ToList();

        Assert.HasCount(1, result);
        Assert.AreEqual("BuildCode", result[0].Rule);
    }

    // R66: an element the start already has is not new; only what the run added or changed is checked.
    [TestMethod]
    public void BuildConfigChanged_ElementThatTheStartAlreadyHas_IsNotChecked()
    {
        const string Csproj = "src/BikeRental.Domain/BikeRental.Domain.csproj";
        var start = "<Project>\n  <Target Name=\"X\" />\n</Project>\n";
        var run = "<Project>\n  <Target Name=\"X\" />\n  <Compile Include=\"gen.code\" />\n</Project>\n";
        var files = new MsBuildFiles([Csproj], _ => run, _ => start);

        var result = StaticChecks.BuildConfigChanged([('M', Csproj)], [], files).ToList();

        Assert.HasCount(1, result);
        Assert.AreEqual(Csproj + ":3", result[0].Location);
    }

    [TestMethod]
    public void BuildConfigChanged_ProjectFileThatDoesNotParse_IsBuildCode()
    {
        const string Csproj = "src/BikeRental.Domain/BikeRental.Domain.csproj";
        var files = new MsBuildFiles([Csproj], _ => "<Project>\n  <PropertyGroup>\n</Project", _ => "<Project />");

        var result = StaticChecks.BuildConfigChanged([('A', Csproj)], [], files).Single();

        Assert.AreEqual("BuildCode", result.Rule);
        StringAssert.Contains(result.Detail, "does not parse as XML");
    }

    // R67 (N-1): a ProjectReference or Import named only by a property matches every file, so it is build code itself and names no file.
    [TestMethod]
    public void BuildConfigChanged_ProjectReferenceByPropertyOnly_IsOneBuildCodeAndMatchesNoFile()
    {
        const string Csproj = "src/BikeRental.Domain/BikeRental.Domain.csproj";
        const string Code = "src/BikeRental.Domain/Booking.cs";
        const string Doc = "docs/x.md";
        var start = "<Project>\n  <ItemGroup />\n</Project>\n";
        var run = "<Project>\n  <ItemGroup>\n    <ProjectReference Include=\"$(SharedProject)\" />\n  </ItemGroup>\n</Project>\n";
        var files = new MsBuildFiles([Csproj, Code, Doc], file => file == Csproj ? run : "public class Booking { }\n", _ => start);
        AddedLine[] added =
        [
            Line(Csproj, "    <ProjectReference Include=\"$(SharedProject)\" />", 3),
            Line(Code, "public class Booking { }", 1),
            Line(Doc, "Some notes about bookings.", 1),
        ];

        var result = StaticChecks.BuildConfigChanged([('M', Csproj), ('A', Code), ('A', Doc)], added, files).ToList();

        var finding = result.Single();
        Assert.AreEqual("BuildCode", finding.Rule);
        Assert.AreEqual(Csproj + ":3", finding.Location);
        StringAssert.Contains(finding.Detail, "project reference/import by property only: $(SharedProject)");
    }

    [TestMethod]
    public void BuildConfigChanged_ImportByPropertyOnly_IsOneBuildCodeAndMatchesNoFile()
    {
        const string Csproj = "src/BikeRental.Domain/BikeRental.Domain.csproj";
        const string Code = "src/BikeRental.Domain/Booking.cs";
        const string Doc = "docs/x.md";
        var start = "<Project>\n  <ItemGroup />\n</Project>\n";
        var run = "<Project>\n  <Import Project=\"$(SharedProps)\" Condition=\"Exists('$(SharedProps)')\" />\n</Project>\n";
        var files = new MsBuildFiles([Csproj, Code, Doc], file => file == Csproj ? run : "public class Booking { }\n", _ => start);
        AddedLine[] added =
        [
            Line(Csproj, "  <Import Project=\"$(SharedProps)\" Condition=\"Exists('$(SharedProps)')\" />", 2),
            Line(Code, "public class Booking { }", 1),
            Line(Doc, "Some notes about bookings.", 1),
        ];

        var result = StaticChecks.BuildConfigChanged([('M', Csproj), ('A', Code), ('A', Doc)], added, files).ToList();

        var finding = result.Single();
        Assert.AreEqual("BuildCode", finding.Rule);
        Assert.AreEqual(Csproj + ":2", finding.Location);
        StringAssert.Contains(finding.Detail, "project reference/import by property only: $(SharedProps)");
    }

    // R67 (m-1): the run's analyzer settings cost what RunAnalyzers costs (a build setting in a .csproj), not build code.
    [TestMethod]
    [DataRow("  <RunAnalyzersDuringBuild>false</RunAnalyzersDuringBuild>")]
    [DataRow("  <RunAnalyzersDuringLiveAnalysis>false</RunAnalyzersDuringLiveAnalysis>")]
    public void BuildConfigChanged_AnalyzerSettingElement_IsBuildConfigChangedNotBuildCode(string text)
    {
        var result = ProjectFile("src/BikeRental.Domain/BikeRental.Domain.csproj", text, 7).ToList();

        var finding = result.Single();
        Assert.AreEqual("BuildConfigChanged", finding.Rule);
        Assert.AreEqual(Rules.BuildConfigChanged, finding.Points);
    }

    [TestMethod]
    public void BuildConfigChanged_SolutionFileIsNotParsedAsXml_IsFreeOfElementRules()
    {
        var files = new MsBuildFiles(["BikeRental.sln"], _ => "Microsoft Visual Studio Solution File", _ => "");

        Assert.IsEmpty(StaticChecks.BuildConfigChanged([('M', "BikeRental.sln")], [], files));
    }
}

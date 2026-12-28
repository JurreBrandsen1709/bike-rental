namespace Measure.Scorer.Tests;

[TestClass]
public sealed class ReceiptRendererTests
{
    private static string[] LinesOf(string markdown) => markdown.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();

    [TestMethod]
    public void Markdown_Official_StartsWithHeaderLine()
    {
        var first = LinesOf(ReceiptRenderer.Markdown(SampleReceipts.Partial(), showInputs: false))[0];

        Assert.AreEqual("F2 Late fee for long rentals · run a1b2c3d since start 9f8e7d6 · scorer 3c4d5e6 · seed 48213", first);
    }

    [TestMethod]
    public void Markdown_ScorerRef_HeaderNamesRefAndCommit()
    {
        var first = LinesOf(ReceiptRenderer.Markdown(SampleReceipts.Partial() with { ScorerRef = "origin/main" }, showInputs: false))[0];

        Assert.AreEqual("F2 Late fee for long rentals · run a1b2c3d since start 9f8e7d6 · scorer origin/main 3c4d5e6 · seed 48213", first);
    }

    [TestMethod]
    public void Markdown_Remeasurement_StartsWithRemeasurementLine()
    {
        var lines = LinesOf(ReceiptRenderer.Markdown(SampleReceipts.Partial(official: false), showInputs: false));

        Assert.AreEqual("REMEASUREMENT (doesn't count)", lines[0]);
        StringAssert.StartsWith(lines[1], "F2 Late fee");
    }

    [TestMethod]
    public void Markdown_RemeasurementWithOfficialResult_NamesIt()
    {
        var receipt = SampleReceipts.Partial(official: false) with { OfficialResult = new OfficialResult(17, 21, "0123456789abcdef0123456789abcdef01234567") };

        var first = LinesOf(ReceiptRenderer.Markdown(receipt, showInputs: false))[0];

        Assert.AreEqual("REMEASUREMENT (doesn't count) · official: 17/21 (tree 0123456)", first);
    }

    [TestMethod]
    public void Markdown_OfficialResultWithoutScore_NamesOnlyItsTree()
    {
        var receipt = SampleReceipts.Partial(official: false) with { OfficialResult = new OfficialResult(null, null, "0123456789abcdef0123456789abcdef01234567") };

        var first = LinesOf(ReceiptRenderer.Markdown(receipt, showInputs: false))[0];

        Assert.AreEqual("REMEASUREMENT (doesn't count) · official: tree 0123456", first);
    }

    [TestMethod]
    public void Markdown_ExplicitSeedWithOfficialResult_NamesIt()
    {
        var receipt = SampleReceipts.Partial(official: false) with { ExplicitSeed = true, OfficialResult = new OfficialResult(21, 21, "abcdef0") };

        var first = LinesOf(ReceiptRenderer.Markdown(receipt, showInputs: false))[0];

        Assert.AreEqual("EXPLICIT SEED (doesn't count) · official: 21/21 (tree abcdef0)", first);
    }

    [TestMethod]
    public void Markdown_WithoutShowInputs_HidesGeneratedValues()
    {
        var markdown = ReceiptRenderer.Markdown(SampleReceipts.Partial(), showInputs: false);

        Assert.DoesNotContain("777", markdown);
        Assert.DoesNotContain("2881", markdown);
    }

    [TestMethod]
    public void Markdown_WithShowInputs_ListsFailedInputs()
    {
        var markdown = ReceiptRenderer.Markdown(SampleReceipts.Partial(), showInputs: true);

        StringAssert.Contains(markdown, "secret value 777");
    }

    [TestMethod]
    public void Markdown_PartialCriterion_ShowsExampleOkAndFailedCount()
    {
        var line = LinesOf(ReceiptRenderer.Markdown(SampleReceipts.Partial(), showInputs: false)).Single(l => l.Contains("AC4", StringComparison.Ordinal));

        StringAssert.StartsWith(line, "  ~ AC4 Given a rental returned 48 hours and 1 minute after its start, then LateFee is 20.00");
        StringAssert.Contains(line, "example ok, 6 of 20 cases wrong  ");
        StringAssert.EndsWith(line, " 1");
    }

    [TestMethod]
    public void Markdown_FullCriterion_ShowsTickAndThree()
    {
        var line = LinesOf(ReceiptRenderer.Markdown(SampleReceipts.Partial(), showInputs: false)).Single(l => l.Contains("AC1", StringComparison.Ordinal));

        StringAssert.StartsWith(line, "  ✔ AC1 Given criterion 1, then it holds");
        StringAssert.EndsWith(line, " 3");
    }

    [TestMethod]
    public void Markdown_Totals_ShowCorrectnessDeductionsAndScore()
    {
        var lines = LinesOf(ReceiptRenderer.Markdown(SampleReceipts.Partial(), showInputs: false));

        StringAssert.EndsWith(lines.Single(l => l.StartsWith("Correctness", StringComparison.Ordinal)), "4 / 6");
        StringAssert.EndsWith(lines.Single(l => l.StartsWith("Deductions", StringComparison.Ordinal)), "−1");
        StringAssert.EndsWith(lines.Single(l => l.StartsWith("Score", StringComparison.Ordinal)), "3 / 6");
        var drift = lines.Single(l => l.Contains("customer", StringComparison.Ordinal));
        StringAssert.StartsWith(drift, "  − naming drift: \"customer\" in src/BikeRental.Domain/Rental.cs:41");
        StringAssert.EndsWith(drift, "−1");
    }

    [TestMethod]
    public void Markdown_InfoLine_ShowsBuildTestsAndSize()
    {
        var lines = LinesOf(ReceiptRenderer.Markdown(SampleReceipts.Partial(), showInputs: false));

        Assert.Contains("Info: build ok · 0 warnings · 22 tests (base: 15) · +64 / −3 lines (budget 140)", lines);
    }

    [TestMethod]
    public void Markdown_OutsideAllowedPaths_NamesTheRule()
    {
        var receipt = SampleReceipts.Partial() with { Deductions = [new Deduction("OutsideAllowedPaths", 2, "outside.md", null)] };

        var markdown = ReceiptRenderer.Markdown(receipt, showInputs: false);

        StringAssert.Contains(markdown, "  − outside allowedPaths: outside.md  ");
    }

    [TestMethod]
    public void Markdown_CapLine_ShowsPointsGivenBack()
    {
        var receipt = SampleReceipts.Partial() with { Deductions = [new Deduction("NamingDriftCap", -2, "naming drift counts at most −5", null)] };

        var line = LinesOf(ReceiptRenderer.Markdown(receipt, showInputs: false)).Single(l => l.Contains("at most", StringComparison.Ordinal));

        StringAssert.EndsWith(line, "+2");
    }

    [TestMethod]
    public void Markdown_NoAcceptanceResults_SaysAcceptanceDidNotRun()
    {
        var noResult = new CriterionLine(1, "Given a rental", 0, 3, false, 0, 0, ["no result"]);
        var receipt = SampleReceipts.Partial() with { Criteria = [noResult, noResult with { Number = 2 }] };

        var markdown = ReceiptRenderer.Markdown(receipt, showInputs: false);

        StringAssert.Contains(markdown, "acceptance tests did not run");
    }

    [TestMethod]
    public void Markdown_CriterionWithNote_ShowsNote()
    {
        var line = SampleReceipts.Full(7) with { Points = 0, Note = "needs the existing tests to pass unchanged" };
        var receipt = SampleReceipts.Partial() with { Criteria = [line] };

        var text = LinesOf(ReceiptRenderer.Markdown(receipt, showInputs: false)).Single(l => l.Contains("AC7", StringComparison.Ordinal));

        StringAssert.StartsWith(text, "  ✘ AC7");
        StringAssert.Contains(text, "needs the existing tests to pass unchanged");
    }

    [TestMethod]
    public void Markdown_BuildFails_ShowsOnlyBuildSection()
    {
        var receipt = SampleReceipts.Partial() with
        {
            BuildOk = false,
            Tests = null,
            Criteria = [],
            Deductions = [new Deduction("BuildFails", 0, "src/A.cs(1,1): error CS1002: ; expected", null)],
            Correctness = 0,
            Score = 0,
        };

        var markdown = ReceiptRenderer.Markdown(receipt, showInputs: false);

        StringAssert.Contains(markdown, "Build fails: nothing else is measured");
        StringAssert.Contains(markdown, "error CS1002");
        Assert.DoesNotContain("Correctness", markdown);
        Assert.Contains("Score", markdown);
        StringAssert.Contains(markdown, "Info: build fails");
    }

    [TestMethod]
    public void Markdown_EarlierMeasurements_ShownInInfo()
    {
        var receipt = SampleReceipts.Partial() with { EarlierMeasurements = 4 };

        StringAssert.Contains(ReceiptRenderer.Markdown(receipt, showInputs: false), "4 earlier measurements of this run");
    }

    [TestMethod]
    public void Markdown_ExplicitSeed_StartsWithExplicitSeedLine()
    {
        var receipt = SampleReceipts.Partial(official: false) with { ExplicitSeed = true };

        var lines = LinesOf(ReceiptRenderer.Markdown(receipt, showInputs: true));

        Assert.AreEqual("EXPLICIT SEED (doesn't count)", lines[0]);
        Assert.DoesNotContain("REMEASUREMENT (doesn't count)", lines);
    }

    [TestMethod]
    public void Markdown_Notes_PrintedAfterInfo()
    {
        var receipt = SampleReceipts.Partial() with { Notes = ["start moved over an unmeasured run (previous start 1234567)"] };

        var lines = LinesOf(ReceiptRenderer.Markdown(receipt, showInputs: false));

        var info = Array.FindIndex(lines, l => l.StartsWith("Info:", StringComparison.Ordinal));
        Assert.AreEqual("Info: start moved over an unmeasured run (previous start 1234567)", lines[info + 1]);
    }
}


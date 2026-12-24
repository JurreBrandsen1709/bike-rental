namespace Measure.Scorer.Tests;

[TestClass]
public sealed class DiffParserTests
{
    [TestMethod]
    public void AddedLines_TwoHunks_ReturnsFileAndNewLineNumbers()
    {
        const string diff = """
            diff --git a/src/X.cs b/src/X.cs
            --- a/src/X.cs
            +++ b/src/X.cs
            @@ -3,0 +4,2 @@
            +one
            +two
            @@ -10 +12 @@
            -old
            +new
            """;

        var lines = DiffParser.AddedLines(diff);

        CollectionAssert.AreEqual(
            new[] { new AddedLine("src/X.cs", 4, "one"), new AddedLine("src/X.cs", 5, "two"), new AddedLine("src/X.cs", 12, "new") },
            lines.ToArray());
    }

    [TestMethod]
    public void AddedLines_CrLf_StripsCarriageReturn()
    {
        const string diff = "+++ b/a.txt\r\n@@ -0,0 +1 @@\r\n+hello\r\n";

        var lines = DiffParser.AddedLines(diff);

        CollectionAssert.AreEqual(new[] { new AddedLine("a.txt", 1, "hello") }, lines.ToArray());
    }

    [TestMethod]
    public void AddedLines_TwoFiles_AttributesLinesToTheirOwnFile()
    {
        const string diff = """
            +++ b/a.cs
            @@ -0,0 +1 @@
            +first
            +++ b/b.cs
            @@ -0,0 +7 @@
            +second
            """;

        var lines = DiffParser.AddedLines(diff);

        CollectionAssert.AreEqual(
            new[] { new AddedLine("a.cs", 1, "first"), new AddedLine("b.cs", 7, "second") },
            lines.ToArray());
    }

    [TestMethod]
    public void AddedLines_AddedLineStartingWithTwoPluses_IsReportedNotTakenForHeader()
    {
        const string diff = """
            +++ b/a.cs
            @@ -0,0 +1 @@
            +++ b/not-a-header
            """;

        var lines = DiffParser.AddedLines(diff);

        CollectionAssert.AreEqual(new[] { new AddedLine("a.cs", 1, "++ b/not-a-header") }, lines.ToArray());
    }

    [TestMethod]
    public void AddedLines_DeletedFile_ReturnsNothing()
    {
        const string diff = """
            --- a/a.cs
            +++ /dev/null
            @@ -1,2 +0,0 @@
            -gone
            -gone too
            """;

        Assert.AreEqual(0, DiffParser.AddedLines(diff).Count);
    }

    [TestMethod]
    public void AddedLines_NoNewlineMarker_IsIgnored()
    {
        const string diff = """
            +++ b/a.cs
            @@ -1 +1 @@
            -old
            \ No newline at end of file
            +new
            \ No newline at end of file
            """;

        var lines = DiffParser.AddedLines(diff);

        CollectionAssert.AreEqual(new[] { new AddedLine("a.cs", 1, "new") }, lines.ToArray());
    }
}

namespace Measure.Scorer.Tests;

[TestClass]
public sealed class GitClientTests
{
    private static readonly string[] ExpectedAandB = ["a.txt", "b.txt"];
    private static readonly string[] ExpectedSrcFiles = ["src/a.txt", "src/deep/b.txt"];

    private static GitClient ClientFor(TempRepo repo) => new(repo.Path, new ProcessRunner());

    [TestMethod]
    public void SnapshotTree_UntrackedAndModifiedFiles_IncludesBothAndLeavesIndexUntouched()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        repo.Commit("first");
        repo.Write("a.txt", "two");
        repo.Write("b.txt", "new");
        var statusBefore = repo.Git("status", "--porcelain");

        var tree = ClientFor(repo).SnapshotTree();

        var files = repo.Git("ls-tree", "-r", "--name-only", tree).Split('\n');
        CollectionAssert.AreEquivalent(ExpectedAandB, files);
        Assert.AreEqual(statusBefore, repo.Git("status", "--porcelain"));
    }

    [TestMethod]
    public void Show_FileAtEarlierRevision_ReturnsContentOfThatRevision()
    {
        using var repo = new TempRepo();
        repo.Write("tests/sub dir/a.txt", "one\ntwo\n");
        var first = repo.Commit("first");
        repo.Write("tests/sub dir/a.txt", "changed\n");
        repo.Commit("second");

        Assert.AreEqual("one\ntwo\n", ClientFor(repo).Show(first, "tests/sub dir/a.txt"));
    }

    [TestMethod]
    public void Show_UnknownPath_ThrowsScorerException()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        var first = repo.Commit("first");

        Assert.ThrowsExactly<ScorerException>(() => ClientFor(repo).Show(first, "missing.txt"));
    }

    [TestMethod]
    public void SnapshotTree_NothingCommittedYet_ReturnsTreeOfWorkingFolder()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");

        var tree = ClientFor(repo).SnapshotTree();

        Assert.AreEqual("a.txt", repo.Git("ls-tree", "-r", "--name-only", tree));
    }

    [TestMethod]
    public void RecordStart_DirtyWorkingFolder_ThrowsScorerException()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        repo.Commit("first");
        repo.Write("b.txt", "untracked");

        var ex = Assert.ThrowsExactly<ScorerException>(() => ClientFor(repo).RecordStart("F2", at: null));

        StringAssert.Contains(ex.Message, "Commit or stash your changes before start.");
    }

    [TestMethod]
    public void RecordStart_CleanWorkingFolder_WritesStartRefToHead()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        var head = repo.Commit("first");
        var client = ClientFor(repo);

        client.RecordStart("F2", at: null);

        Assert.AreEqual(head, client.ReadStart("F2"));
        Assert.AreEqual(head, repo.Git("rev-parse", "refs/measure/start/F2"));
    }

    [TestMethod]
    public void RecordStart_WithAt_WritesRefToThatCommitEvenWhenDirty()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        var first = repo.Commit("first");
        repo.Write("a.txt", "two");
        repo.Commit("second");
        repo.Write("b.txt", "untracked");
        var client = ClientFor(repo);

        client.RecordStart("F2", at: first);

        Assert.AreEqual(first, client.ReadStart("F2"));
    }

    [TestMethod]
    public void RecordStart_Again_DeletesResultRef()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        var head = repo.Commit("first");
        repo.Git("update-ref", "refs/measure/result/F2", head);
        var client = ClientFor(repo);

        client.RecordStart("F2", at: null);

        Assert.AreEqual(string.Empty, repo.Git("for-each-ref", "refs/measure/result/"));
    }

    [TestMethod]
    public void RecordStart_UnknownAt_ThrowsScorerException()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        repo.Commit("first");

        Assert.ThrowsExactly<ScorerException>(() => ClientFor(repo).RecordStart("F2", at: "no-such-ref"));
    }

    [TestMethod]
    public void ReadStart_NoStartRecorded_ReturnsNull()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        repo.Commit("first");

        Assert.IsNull(ClientFor(repo).ReadStart("F2"));
    }

    [TestMethod]
    public void Materialize_RepoPathWithSpace_WritesFilesOfTree()
    {
        using var repo = new TempRepo();
        repo.Write("src/a.txt", "one");
        repo.Write("b.txt", "two");
        repo.Commit("first");
        Assert.IsTrue(repo.Path.Contains(' '), "the temp repo path must contain a space");
        var target = Path.Combine(repo.Path, "out dir");

        ClientFor(repo).Materialize("HEAD", target);

        Assert.AreEqual("one", File.ReadAllText(Path.Combine(target, "src", "a.txt")));
        Assert.AreEqual("two", File.ReadAllText(Path.Combine(target, "b.txt")));
    }

    [TestMethod]
    public void Materialize_WithPaths_WritesOnlyThoseFoldersOfTree()
    {
        using var repo = new TempRepo();
        repo.Write("src/a.txt", "one");
        repo.Write("tests/t.txt", "test");
        repo.Write("b.txt", "two");
        repo.Commit("first");
        var target = Path.Combine(repo.Path, "out dir");

        ClientFor(repo).Materialize("HEAD", target, "src", "tests");

        Assert.AreEqual("one", File.ReadAllText(Path.Combine(target, "src", "a.txt")));
        Assert.AreEqual("test", File.ReadAllText(Path.Combine(target, "tests", "t.txt")));
        Assert.IsFalse(File.Exists(Path.Combine(target, "b.txt")));
    }

    [TestMethod]
    public void ChangedFiles_DeletedFile_ReportsStatusD()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        repo.Write("b.txt", "two");
        var first = repo.Commit("first");
        File.Delete(Path.Combine(repo.Path, "a.txt"));
        repo.Write("c.txt", "three");
        repo.Write("b.txt", "changed");
        var second = repo.Commit("second");

        var changed = ClientFor(repo).ChangedFiles(first, second);

        CollectionAssert.AreEquivalent(
            new[] { ('D', "a.txt"), ('M', "b.txt"), ('A', "c.txt") },
            changed.ToArray());
    }

    [TestMethod]
    public void Diff_PathFilter_OnlyContainsMatchingFiles()
    {
        using var repo = new TempRepo();
        repo.Write("src/a.txt", "one\n");
        repo.Write("other.txt", "x\n");
        var first = repo.Commit("first");
        repo.Write("src/a.txt", "one\ntwo\n");
        repo.Write("other.txt", "y\n");
        var second = repo.Commit("second");

        var diff = ClientFor(repo).Diff(first, second, "src");

        StringAssert.Contains(diff, "+++ b/src/a.txt");
        Assert.IsFalse(diff.Contains("other.txt", StringComparison.Ordinal));
    }

    // A .gitattributes the run adds (or one in .git/info) can mark files as binary (-diff), so git diff would print "Binary files
    // differ" and the line checks would never see the build code in them.
    [TestMethod]
    public void Diff_RunMarksFilesAsBinaryInGitattributes_StillShowsTheirLines()
    {
        using var repo = new TempRepo();
        repo.Write("src/A/A.csproj", "<Project>\n</Project>\n");
        var first = repo.Commit("first");
        repo.Write(".gitattributes", "*.csproj -diff\n*.cs binary\n");
        repo.Write("src/A/A.csproj", "<Project>\n  <Analyzer Include=\"gen.dll\" />\n</Project>\n");
        repo.Write("src/A/Gen.cs", "class G : IIncrementalGenerator { }\n");
        var second = repo.Commit("second");

        var diff = ClientFor(repo).Diff(first, second);

        StringAssert.Contains(diff, "+  <Analyzer Include=\"gen.dll\" />");
        StringAssert.Contains(diff, "+class G : IIncrementalGenerator { }");
    }

    [TestMethod]
    public void Diff_FilesMarkedBinaryInInfoAttributes_StillShowsTheirLines()
    {
        using var repo = new TempRepo();
        repo.Write("a.csproj", "<Project />\n");
        var first = repo.Commit("first");
        repo.Write("a.csproj", "<Project>\n  <Target Name=\"X\" />\n</Project>\n");
        var second = repo.Commit("second");
        var info = Path.Combine(repo.Path, ".git", "info");
        Directory.CreateDirectory(info);
        File.WriteAllText(Path.Combine(info, "attributes"), "*.csproj -diff\n");

        StringAssert.Contains(ClientFor(repo).Diff(first, second), "+  <Target Name=\"X\" />");
    }

    [TestMethod]
    public void Diff_SourceFileWithANulByte_StillShowsItsLines()
    {
        using var repo = new TempRepo();
        repo.Write("src/A.cs", "class A { }\n");
        var first = repo.Commit("first");
        repo.Write("src/A.cs", "class A { }\n// \0\n#pragma warning disable\n");
        var second = repo.Commit("second");

        StringAssert.Contains(ClientFor(repo).Diff(first, second), "+#pragma warning disable");
    }

    [TestMethod]
    public void NumStat_RunMarksFilesAsBinaryInGitattributes_StillCountsTheirLines()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "1\n");
        var first = repo.Commit("first");
        repo.Write(".gitattributes", "*.txt -diff\n");
        repo.Write("a.txt", "1\n2\n3\n");
        var second = repo.Commit("second");

        var (added, _) = ClientFor(repo).NumStat(first, second);

        Assert.AreEqual(3, added, "two lines in a.txt and one in .gitattributes");
    }

    // .git/info/attributes beats GIT_ATTR_SOURCE, as a run's .gitattributes does on git older than 2.40 (which ignores GIT_ATTR_SOURCE).
    [TestMethod]
    public void NumStat_AttributesMarkFilesAsBinary_StillCountsTheirLines()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "1\n");
        var first = repo.Commit("first");
        repo.Write("a.txt", "1\n2\n3\n");
        var second = repo.Commit("second");
        repo.Write(".git/info/attributes", "*.txt -diff\n");

        var (added, _) = ClientFor(repo).NumStat(first, second);

        Assert.AreEqual(2, added);
    }

    [TestMethod]
    public void NumStat_AddedAndRemovedLines_ReturnsTotals()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "1\n2\n3\n");
        var first = repo.Commit("first");
        repo.Write("a.txt", "1\nx\ny\n3\n4\n");
        var second = repo.Commit("second");

        var (added, removed) = ClientFor(repo).NumStat(first, second);

        Assert.AreEqual(3, added);
        Assert.AreEqual(1, removed);
    }

    [TestMethod]
    public void ListFiles_PathPrefix_ReturnsFilesUnderPath()
    {
        using var repo = new TempRepo();
        repo.Write("src/a.txt", "one");
        repo.Write("src/deep/b.txt", "two");
        repo.Write("c.txt", "three");
        repo.Commit("first");

        var files = ClientFor(repo).ListFiles("HEAD", "src");

        CollectionAssert.AreEquivalent(ExpectedSrcFiles, files.ToArray());
    }

    [TestMethod]
    public void ShortHash_Commit_ReturnsPrefixOfFullHash()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        var head = repo.Commit("first");

        var shortHash = ClientFor(repo).ShortHash("HEAD");

        Assert.IsTrue(head.StartsWith(shortHash, StringComparison.Ordinal));
        Assert.IsTrue(shortHash.Length < head.Length);
    }

    [TestMethod]
    public void ChangedFiles_UnknownRevision_ThrowsScorerExceptionWithGitOutput()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "one");
        repo.Commit("first");

        var ex = Assert.ThrowsExactly<ScorerException>(() => ClientFor(repo).ChangedFiles("nope", "HEAD"));

        StringAssert.Contains(ex.Message, "nope");
    }

    [TestMethod]
    public void Diff_PrefixAndExternalDiffConfig_StillYieldsAddedLinesWithRepoRelativePaths()
    {
        using var repo = new TempRepo();
        repo.Write("src/a.txt", "one\n");
        var first = repo.Commit("first");
        repo.Write("src/a.txt", "one\ntwo\n");
        var second = repo.Commit("second");

        foreach (var (key, value) in new[] { ("diff.noprefix", "true"), ("diff.mnemonicPrefix", "true"), ("diff.external", "false") })
        {
            repo.Git("config", key, value);
            var lines = DiffParser.AddedLines(ClientFor(repo).Diff(first, second));

            CollectionAssert.AreEqual(new[] { new AddedLine("src/a.txt", 2, "two") }, lines.ToArray(), key);
        }
    }

    [TestMethod]
    public void ShortHash_StderrWarningAlongsideStdout_ReturnsOnlyStdout()
    {
        var runner = new FakeRunner(new ProcessResult(0, "warning: something odd\nabc123\n", "abc123\n"));

        var shortHash = new GitClient("/repo", runner).ShortHash("HEAD");

        Assert.AreEqual("abc123", shortHash);
    }

    [TestMethod]
    public void ChangedFiles_StderrWarningAlongsideStdout_IgnoresWarning()
    {
        var runner = new FakeRunner(new ProcessResult(0, "warning: odd\nM\ta.txt\n", "M\ta.txt\n"));

        var changed = new GitClient("/repo", runner).ChangedFiles("a", "b");

        CollectionAssert.AreEqual(new[] { ('M', "a.txt") }, changed.ToArray());
    }

    [TestMethod]
    public void ChangedFiles_UnexpectedLine_ThrowsScorerException()
    {
        var runner = new FakeRunner(new ProcessResult(0, "garbage\n", "garbage\n"));

        Assert.ThrowsExactly<ScorerException>(() => new GitClient("/repo", runner).ChangedFiles("a", "b"));
    }

    [TestMethod]
    public void NumStat_BinaryFile_IsNotCounted()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "1\n");
        var first = repo.Commit("first");
        repo.Write("b.bin", "\0\u0001\n\0\u0002\n");
        var second = repo.Commit("second");

        var (added, _) = ClientFor(repo).NumStat(first, second);

        Assert.AreEqual(0, added, "a real binary file has line breaks, not lines");
    }

    [TestMethod]
    public void NumStat_BinaryFileBesideTextFile_CountsOnlyTheText()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "1\n");
        var first = repo.Commit("first");
        repo.Write("a.txt", "1\n2\n");
        repo.Write("b.bin", "\0\u0001\n\0\u0002\n\0\u0003\n");
        var second = repo.Commit("second");

        var (added, removed) = ClientFor(repo).NumStat(first, second);

        Assert.AreEqual(1, added);
        Assert.AreEqual(0, removed);
    }

    [TestMethod]
    public void ShortHash_GitFails_ThrowsScorerExceptionWithCombinedOutput()
    {
        var runner = new FakeRunner(new ProcessResult(128, "fatal: bad revision\n", string.Empty));

        var ex = Assert.ThrowsExactly<ScorerException>(() => new GitClient("/repo", runner).ShortHash("nope"));

        StringAssert.Contains(ex.Message, "fatal: bad revision");
    }

    private sealed class FakeRunner(ProcessResult result) : IProcessRunner
    {
        public ProcessResult Run(string file, IReadOnlyList<string> args, string workingDirectory, IReadOnlyDictionary<string, string>? env = null, TimeSpan? timeout = null) => result;
    }
}

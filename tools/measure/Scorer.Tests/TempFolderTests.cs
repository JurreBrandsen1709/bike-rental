namespace Measure.Scorer.Tests;

[TestClass]
public sealed class TempFolderTests
{
    [TestMethod]
    public void RealPath_PathThroughSymlinkedFolder_ReturnsTargetPath()
    {
        var root = TempFolder.RealPath(Path.Combine(Path.GetTempPath(), "measure link " + Guid.NewGuid().ToString("N")));
        var target = Path.Combine(root, "target");
        var link = Path.Combine(root, "link");
        Directory.CreateDirectory(Path.Combine(target, "sub"));
        try
        {
            try
            {
                Directory.CreateSymbolicLink(link, "target");
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                Assert.Inconclusive("This machine does not allow creating symbolic links: " + ex.Message);
            }

            Assert.AreEqual(Path.Combine(target, "sub"), TempFolder.RealPath(Path.Combine(link, "sub")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void Create_Always_GivesExistingRealPathAndDeletesOnDispose()
    {
        string path;
        using (var folder = TempFolder.Create())
        {
            path = folder.Path;
            File.WriteAllText(Path.Combine(path, "read-only.txt"), "x");
            File.SetAttributes(Path.Combine(path, "read-only.txt"), FileAttributes.ReadOnly);

            Assert.IsTrue(Directory.Exists(path));
            Assert.AreEqual(TempFolder.RealPath(path), path);
            Assert.IsFalse(path.StartsWith("/var/", StringComparison.Ordinal), "on macOS /var is a symlink to /private/var");
        }

        Assert.IsFalse(Directory.Exists(path));
    }

    [TestMethod]
    public void RealPath_MissingTail_KeepsMissingPart()
    {
        var missing = Path.Combine(TempFolder.RealPath(Path.GetTempPath()), "does-not-exist-" + Guid.NewGuid().ToString("N"), "x");

        Assert.AreEqual(missing, TempFolder.RealPath(missing));
    }
}

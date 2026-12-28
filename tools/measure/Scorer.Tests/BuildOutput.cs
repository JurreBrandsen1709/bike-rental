using System.Text.Json;
using System.Text.Json.Nodes;

namespace Measure.Scorer.Tests;

/// <summary>A project the fake test build loads: its name, its project file relative to the test project, and the types its dll declares.</summary>
internal sealed record LoadedProject(string Name, string ProjectPath, params (string Namespace, string Name)[] Types);

/// <summary>
/// Writes what <c>dotnet build</c> leaves for a test project and <see cref="AssemblyScan.LoadedProjects"/> reads: bin/Debug/net10.0/
/// &lt;name&gt;.deps.json with the test project, one package and the given projects, obj/project.assets.json that places those projects,
/// and a dll per project, the test project's own included.
/// </summary>
internal static class BuildOutput
{
    public const string Bin = "bin/Debug/net10.0";

    private const string Target = ".NETCoreApp,Version=v10.0";

    public static void Write(string workDir, string testProject, params LoadedProject[] projects)
    {
        var projectDir = Path.GetDirectoryName(Path.Combine(workDir, testProject))!;
        var name = Path.GetFileNameWithoutExtension(testProject);
        var bin = Path.Combine(projectDir, Bin);
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(Path.Combine(projectDir, "obj"));

        var targets = new Dictionary<string, object>
        {
            [name + "/1.0.0"] = new { runtime = new Dictionary<string, object> { [name + ".dll"] = new { } } },
            ["MSTest.TestFramework/4.5.3"] = new { runtime = new Dictionary<string, object> { ["lib/net9.0/MSTest.TestFramework.dll"] = new { } } },
        };
        var libraries = new Dictionary<string, object>
        {
            [name + "/1.0.0"] = new { type = "project", serviceable = false, sha512 = string.Empty },
            ["MSTest.TestFramework/4.5.3"] = new { type = "package", serviceable = true, sha512 = "sha512-x" },
        };
        var assetsLibraries = new Dictionary<string, object>
        {
            ["MSTest.TestFramework/4.5.3"] = new { type = "package", path = "mstest.testframework/4.5.3" },
        };
        TinyAssembly.Write(Path.Combine(bin, name + ".dll"), (name, "Tests"));
        foreach (var project in projects)
        {
            var key = project.Name + "/1.0.0";
            targets[key] = new { runtime = new Dictionary<string, object> { [project.Name + ".dll"] = new { assemblyVersion = "1.0.0.0" } } };
            libraries[key] = new { type = "project", serviceable = false, sha512 = string.Empty };
            assetsLibraries[key] = new { type = "project", path = project.ProjectPath, msbuildProject = project.ProjectPath };
            TinyAssembly.Write(Path.Combine(bin, project.Name + ".dll"), project.Types);
        }

        var deps = new
        {
            runtimeTarget = new { name = Target, signature = string.Empty },
            targets = new Dictionary<string, object> { [Target] = targets },
            libraries,
        };
        File.WriteAllText(Path.Combine(bin, name + ".deps.json"), JsonSerializer.Serialize(deps));
        File.WriteAllText(Path.Combine(projectDir, "obj", "project.assets.json"), JsonSerializer.Serialize(new { version = 3, libraries = assetsLibraries }));
    }

    /// <summary>
    /// Adds a library of <paramref name="kind"/> ("package" or "reference") to the deps.json <see cref="Write"/> wrote, with one runtime
    /// file lib/net10.0/&lt;name&gt;.dll, and lets <paramref name="writeDll"/> write that file into bin/.
    /// </summary>
    public static void AddLibrary(string workDir, string testProject, string kind, string name, Action<string> writeDll)
    {
        var projectDir = Path.GetDirectoryName(Path.Combine(workDir, testProject))!;
        var bin = Path.Combine(projectDir, Bin);
        var depsFile = Path.Combine(bin, Path.GetFileNameWithoutExtension(testProject) + ".deps.json");
        var deps = JsonNode.Parse(File.ReadAllText(depsFile))!;
        var key = name + "/1.0.0";
        deps["targets"]![Target]![key] = new JsonObject { ["runtime"] = new JsonObject { [$"lib/net10.0/{name}.dll"] = new JsonObject() } };
        deps["libraries"]![key] = new JsonObject { ["type"] = kind, ["serviceable"] = false, ["sha512"] = string.Empty };
        File.WriteAllText(depsFile, deps.ToJsonString());
        writeDll(Path.Combine(bin, name + ".dll"));
    }

    /// <summary>The clean output of the base test project: it loads the three src projects, which declare only BikeRental.* types.</summary>
    public static void WriteBaseTests(string workDir) =>
        Write(
            workDir,
            "tests/BikeRental.Tests/BikeRental.Tests.csproj",
            new LoadedProject("BikeRental.Api", "../../src/BikeRental.Api/BikeRental.Api.csproj", (string.Empty, "Program")),
            new LoadedProject("BikeRental.Domain", "../../src/BikeRental.Domain/BikeRental.Domain.csproj", ("BikeRental.Domain", "Rental")));

    /// <summary>The clean output of the scorer's acceptance tests.</summary>
    public static void WriteAcceptance(string workDir) =>
        Write(
            workDir,
            "tools/measure/Acceptance/Acceptance.csproj",
            new LoadedProject("BikeRental.Api", "../../../src/BikeRental.Api/BikeRental.Api.csproj", (string.Empty, "Program")),
            new LoadedProject("BikeRental.Domain", "../../../src/BikeRental.Domain/BikeRental.Domain.csproj", ("BikeRental.Domain", "Rental")));
}

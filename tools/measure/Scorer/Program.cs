using System.Globalization;
using System.Text;

namespace Measure.Scorer;

internal abstract record Command;

/// <summary><paramref name="ScorerDir"/> holds the scorer's features.json; without it the feature id is not checked (tests only).</summary>
internal sealed record StartCommand(string Feature, string Repo, string? At, bool Force = false, string? ScorerDir = null) : Command;

internal sealed record MeasureCommandArgs(string Feature, string Repo, string ScorerDir, string ScorerCommit, int? Seed, string? ScorerRef = null) : Command;

internal sealed record CompareCommand(IReadOnlyList<string> X, IReadOnlyList<string> Y) : Command;

internal sealed class UsageException(string message) : Exception(message);

internal static class Program
{
    private const string Usage = """
        Usage:
          measure start <feature> --repo <path> --scorer-dir <path> [--at <ref>] [--force]
          measure measure <feature> --repo <path> --scorer-dir <path> --scorer-commit <sha> [--scorer-ref <name>] [--seed <int>]
          measure compare <receipt-x.json> <receipt-y.json>
          measure compare --x <receipt>... --y <receipt>...

        start refuses to replace a start that was never measured; --force does it anyway, and the next receipt says so.
        A measurement with --seed never counts and needs an official measurement first: use it to investigate failing cases.
        """;

    private const string HomeVariable = "MEASURE_HOME";

    internal static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
            return ParseArgs(args) switch
            {
                StartCommand start => Start(start),
                MeasureCommandArgs measure => Measure(measure),
                CompareCommand compare => Compare(compare),
                var other => NotImplemented(other),
            };
        }
        catch (UsageException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine(Usage);
            return 2;
        }
        catch (ScorerException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
    }

    private static int Start(StartCommand command)
    {
        var git = new GitClient(command.Repo, new ProcessRunner());
        new StartRun(git, new RunLog(Home(), git), Console.Out).Run(command);
        return 0;
    }

    private static int Measure(MeasureCommandArgs command)
    {
        var runner = new ProcessRunner();
        var git = new GitClient(command.Repo, runner);
        var log = new RunLog(Home(), git);
        return new MeasureCommand(git, new DotnetSteps(runner), log, Console.Out, Console.Error).Run(command);
    }

    private static int Compare(CompareCommand command)
    {
        Console.Out.Write(Comparer.Compare([.. command.X.Select(Comparer.ReadReceipt)], [.. command.Y.Select(Comparer.ReadReceipt)]));
        return 0;
    }

    private static int NotImplemented(Command command)
    {
        Console.Error.WriteLine($"{command.GetType().Name}: not implemented");
        return 2;
    }

    // MEASURE_HOME is an undocumented hook for tests and scripts to keep their log away from the student's real one.
    // A receipt measured with another log folder says where its log is.
    private static string Home() =>
        Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home
            ? home
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    internal static Command ParseArgs(string[] args)
    {
        if (args.Length == 0)
        {
            throw new UsageException("No command given.");
        }

        var rest = args[1..];
        return args[0] switch
        {
            "start" => ParseStart(rest),
            "measure" => ParseMeasure(rest),
            "compare" => ParseCompare(rest),
            var other => throw new UsageException($"Unknown command '{other}'."),
        };
    }

    private static StartCommand ParseStart(string[] args)
    {
        const string Force = "--force";
        var force = args.Contains(Force);
        var (feature, options) = ParseFeatureAndOptions([.. args.Where(arg => arg != Force)]);
        return new StartCommand(feature, Required(options, "--repo"), options.GetValueOrDefault("--at"), force, Required(options, "--scorer-dir"));
    }

    private static MeasureCommandArgs ParseMeasure(string[] args)
    {
        var (feature, options) = ParseFeatureAndOptions(args);
        int? seed = null;
        if (options.TryGetValue("--seed", out var seedText))
        {
            seed = int.TryParse(seedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : throw new UsageException($"--seed must be an integer, got '{seedText}'.");
        }

        return new MeasureCommandArgs(
            feature,
            Required(options, "--repo"),
            Required(options, "--scorer-dir"),
            Required(options, "--scorer-commit"),
            seed,
            options.GetValueOrDefault("--scorer-ref"));
    }

    private static CompareCommand ParseCompare(string[] args)
    {
        if (args.Length == 2 && !args[0].StartsWith("--", StringComparison.Ordinal) && !args[1].StartsWith("--", StringComparison.Ordinal))
        {
            return new CompareCommand([args[0]], [args[1]]);
        }

        var sides = new Dictionary<string, List<string>> { ["--x"] = [], ["--y"] = [] };
        List<string>? current = null;
        foreach (var arg in args)
        {
            if (sides.TryGetValue(arg, out var side))
            {
                current = side;
            }
            else if (current is null || arg.StartsWith("--", StringComparison.Ordinal))
            {
                throw new UsageException($"Unexpected argument '{arg}'.");
            }
            else
            {
                current.Add(arg);
            }
        }

        if (sides["--x"].Count == 0 || sides["--y"].Count == 0)
        {
            throw new UsageException("compare needs two receipts, or --x and --y with at least one receipt each.");
        }

        return new CompareCommand(sides["--x"], sides["--y"]);
    }

    // Parses "<feature> --name value ..." into the feature id and a name/value map.
    private static (string Feature, Dictionary<string, string> Options) ParseFeatureAndOptions(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new UsageException("A feature id is required (for example F2).");
        }

        var options = new Dictionary<string, string>();
        for (var i = 1; i < args.Length; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                throw new UsageException($"Expected '--name value', got '{args[i]}'.");
            }

            options[args[i]] = args[i + 1];
        }

        return (args[0], options);
    }

    private static string Required(Dictionary<string, string> options, string name) =>
        options.TryGetValue(name, out var value) ? value : throw new UsageException($"Missing {name}.");
}

using System.Text.Json;

namespace Measure.Acceptance;

/// <summary>
/// Runs one acceptance criterion: the example from the spec (case 0) and generated cases from a seed. Every case is judged on its own,
/// so one failing case does not hide the others. The outcome goes to <c>&lt;MEASURE_RESULTS_DIR&gt;/&lt;feature&gt;-AC&lt;number&gt;.json</c>
/// for the scorer, and the test fails when any case failed.
/// </summary>
public static class Criterion
{
    // Must stay equal to Rules.GeneratedCases in tools/measure/Scorer. This project cannot reference the scorer: it is copied into the run.
    private const int GeneratedCases = 20;

    private const string SeedVariable = "MEASURE_SEED";
    private const string ResultsDirVariable = "MEASURE_RESULTS_DIR";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static void Check<T>(string feature, int number, T example, Func<Random, T> generate, Action<T> verify) =>
        CheckAsync(feature, number, example, generate, input =>
        {
            verify(input);
            return Task.CompletedTask;
        }).GetAwaiter().GetResult();

    public static async Task CheckAsync<T>(string feature, int number, T example, Func<Random, T> generate, Func<T, Task> verify)
    {
        var random = new Random(SeedFor(ReadSeed(), feature, number));
        var failedInputs = new List<string>();

        var exampleOk = await RunCase(() => example, verify, failedInputs);
        for (var i = 0; i < GeneratedCases; i++)
        {
            await RunCase(() => generate(random), verify, failedInputs);
        }

        var result = new Result(feature, number, exampleOk, failedInputs.Count, GeneratedCases + 1, failedInputs);
        WriteResult(result);

        if (failedInputs.Count > 0)
        {
            Assert.Fail($"{feature} AC{number}: {failedInputs.Count} of {result.Total} cases failed (example {(exampleOk ? "passed" : "failed")}):"
                + Environment.NewLine + string.Join(Environment.NewLine, failedInputs));
        }
    }

    /// <summary>Deterministic across processes (<c>HashCode.Combine</c> is randomised per process): seed * 1000 + featureNumber * 10 + number.</summary>
    internal static int SeedFor(int seed, string feature, int number)
    {
        var featureNumber = int.Parse(new string([.. feature.Where(char.IsDigit)]), System.Globalization.CultureInfo.InvariantCulture);
        return unchecked((seed * 1000) + (featureNumber * 10) + number);
    }

    private static int ReadSeed() =>
        int.TryParse(Environment.GetEnvironmentVariable(SeedVariable), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var seed) ? seed : 0;

    // Any exception, also one from the generator, is a failed case: a student's code that crashes must score, not abort the run.
    private static async Task<bool> RunCase<T>(Func<T> input, Func<T, Task> verify, List<string> failedInputs)
    {
        var description = "(input not generated)";
        try
        {
            var value = input();
            description = Describe(value);
            await verify(value);
            return true;
        }
        catch (Exception ex)
        {
            var reason = ex.Message.Split('\n')[0].Trim();
            failedInputs.Add($"{description} -> {ex.GetType().Name}: {reason}");
            return false;
        }
    }

    private static string Describe<T>(T value) => value?.ToString() ?? "null";

    private static void WriteResult(Result result)
    {
        var directory = Environment.GetEnvironmentVariable(ResultsDirVariable);
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, $"{result.Feature}-AC{result.Number}.json"), JsonSerializer.Serialize(result, JsonOptions));
    }

    // The contract with the scorer (Measure.Scorer.CriterionResult): both sides must agree on these names.
    private sealed record Result(string Feature, int Number, bool ExampleOk, int Failed, int Total, IReadOnlyList<string> FailedInputs);
}

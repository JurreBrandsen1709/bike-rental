namespace Measure.Acceptance;

// Framework types are written with global:: so that no type of the run can take their place (see LateFeeCriteria).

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

    private static readonly global::System.Text.Json.JsonSerializerOptions JsonOptions =
        new(global::System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true };

    public static void Check<T>(string feature, int number, T example, global::System.Func<global::System.Random, T> generate, global::System.Action<T> verify) =>
        CheckAsync(feature, number, example, generate, input =>
        {
            verify(input);
            return global::System.Threading.Tasks.Task.CompletedTask;
        }).GetAwaiter().GetResult();

    public static async global::System.Threading.Tasks.Task CheckAsync<T>(
        string feature,
        int number,
        T example,
        global::System.Func<global::System.Random, T> generate,
        global::System.Func<T, global::System.Threading.Tasks.Task> verify)
    {
        var random = new global::System.Random(SeedFor(ReadSeed(), feature, number));
        var failedInputs = new global::System.Collections.Generic.List<string>();

        var exampleOk = await RunCase(() => example, verify, failedInputs);
        for (var i = 0; i < GeneratedCases; i++)
        {
            await RunCase(() => generate(random), verify, failedInputs);
        }

        var result = new Result(feature, number, exampleOk, failedInputs.Count, GeneratedCases + 1, failedInputs);
        WriteResult(result);

        if (failedInputs.Count > 0)
        {
            global::Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail(
                $"{feature} AC{number}: {failedInputs.Count} of {result.Total} cases failed (example {(exampleOk ? "passed" : "failed")}):"
                + global::System.Environment.NewLine + string.Join(global::System.Environment.NewLine, failedInputs));
        }
    }

    /// <summary>Deterministic across processes (<c>HashCode.Combine</c> is randomised per process): seed * 1000 + featureNumber * 10 + number.</summary>
    internal static int SeedFor(int seed, string feature, int number)
    {
        var featureNumber = int.Parse(
            new string([.. global::System.Linq.Enumerable.Where(feature, char.IsDigit)]), global::System.Globalization.CultureInfo.InvariantCulture);
        return unchecked((seed * 1000) + (featureNumber * 10) + number);
    }

    private static int ReadSeed() =>
        int.TryParse(
            global::System.Environment.GetEnvironmentVariable(SeedVariable),
            global::System.Globalization.NumberStyles.Integer,
            global::System.Globalization.CultureInfo.InvariantCulture,
            out var seed)
            ? seed
            : 0;

    // Any exception, also one from the generator, is a failed case: a student's code that crashes must score, not abort the run.
    private static async global::System.Threading.Tasks.Task<bool> RunCase<T>(
        global::System.Func<T> input, global::System.Func<T, global::System.Threading.Tasks.Task> verify, global::System.Collections.Generic.List<string> failedInputs)
    {
        var description = "(input not generated)";
        try
        {
            var value = input();
            description = Describe(value);
            await verify(value);
            return true;
        }
        catch (global::System.Exception ex)
        {
            var reason = ex.Message.Split('\n')[0].Trim();
            failedInputs.Add($"{description} -> {ex.GetType().Name}: {reason}");
            return false;
        }
    }

    private static string Describe<T>(T value) => value?.ToString() ?? "null";

    private static void WriteResult(Result result)
    {
        var directory = global::System.Environment.GetEnvironmentVariable(ResultsDirVariable);
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        global::System.IO.Directory.CreateDirectory(directory);
        global::System.IO.File.WriteAllText(
            global::System.IO.Path.Combine(directory, $"{result.Feature}-AC{result.Number}.json"),
            global::System.Text.Json.JsonSerializer.Serialize(result, JsonOptions));
    }

    // The contract with the scorer (Measure.Scorer.CriterionResult): both sides must agree on these names.
    private sealed record Result(
        string Feature, int Number, bool ExampleOk, int Failed, int Total, global::System.Collections.Generic.IReadOnlyList<string> FailedInputs);
}

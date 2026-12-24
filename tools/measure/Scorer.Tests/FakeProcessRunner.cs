namespace Measure.Scorer.Tests;

/// <summary>Records every call and answers with whatever <paramref name="respond"/> returns for it.</summary>
internal sealed class FakeProcessRunner(Func<RecordedCall, ProcessResult> respond) : IProcessRunner
{
    public List<RecordedCall> Calls { get; } = [];

    public FakeProcessRunner(ProcessResult result)
        : this(_ => result)
    {
    }

    public ProcessResult Run(string file, IReadOnlyList<string> args, string workingDirectory, IReadOnlyDictionary<string, string>? env = null, TimeSpan? timeout = null)
    {
        var call = new RecordedCall(file, args, workingDirectory, env);
        Calls.Add(call);
        return respond(call);
    }
}

internal sealed record RecordedCall(string File, IReadOnlyList<string> Args, string WorkingDirectory, IReadOnlyDictionary<string, string>? Env)
{
    public string CommandLine => File + " " + string.Join(' ', Args);
}

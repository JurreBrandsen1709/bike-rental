using System.Diagnostics;
using System.Text;

namespace Measure.Scorer;

/// <summary>
/// Exit code and what the process wrote. <paramref name="Output"/> is stdout and stderr in the order they arrived (for error messages);
/// <paramref name="StdOut"/> is stdout alone (for parsing).
/// </summary>
internal sealed record ProcessResult(int ExitCode, string Output, string StdOut);

internal interface IProcessRunner
{
    ProcessResult Run(string file, IReadOnlyList<string> args, string workingDirectory, IReadOnlyDictionary<string, string>? env = null);
}

/// <summary>Runs a real process. Arguments go in as a list, so paths with spaces need no quoting on any platform.</summary>
internal sealed class ProcessRunner : IProcessRunner
{
    public ProcessResult Run(string file, IReadOnlyList<string> args, string workingDirectory, IReadOnlyDictionary<string, string>? env = null)
    {
        var startInfo = new ProcessStartInfo(file)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        if (env is not null)
        {
            foreach (var (key, value) in env)
            {
                startInfo.Environment[key] = value;
            }
        }

        var output = new StringBuilder();
        var stdOut = new StringBuilder();
        var gate = new object();

        void Append(string? line, bool isStdOut)
        {
            if (line is null)
            {
                return;
            }

            lock (gate)
            {
                output.AppendLine(line);
                if (isStdOut)
                {
                    stdOut.AppendLine(line);
                }
            }
        }

        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => Append(e.Data, isStdOut: true);
        process.ErrorDataReceived += (_, e) => Append(e.Data, isStdOut: false);

        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new ScorerException($"Could not start '{file}': {ex.Message}");
        }

        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();

        lock (gate)
        {
            return new ProcessResult(process.ExitCode, output.ToString(), stdOut.ToString());
        }
    }
}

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
    /// <summary>Runs the process to its end. <paramref name="timeout"/> bounds the run; <c>null</c> means the implementation's default.</summary>
    ProcessResult Run(
        string file, IReadOnlyList<string> args, string workingDirectory, IReadOnlyDictionary<string, string>? env = null, TimeSpan? timeout = null);
}

/// <summary>Runs a real process. Arguments go in as a list, so paths with spaces need no quoting on any platform.</summary>
/// <remarks>A run that exceeds its timeout (default 15 minutes) is killed with all its child processes and reported as exit code -1.</remarks>
internal sealed class ProcessRunner : IProcessRunner
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(15);

    public ProcessResult Run(
        string file, IReadOnlyList<string> args, string workingDirectory, IReadOnlyDictionary<string, string>? env = null, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultTimeout;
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

        var timedOut = !process.WaitForExit(limit);
        if (timedOut)
        {
            // Student code may hang forever; kill the dotnet host and everything it started, so the scorer can still make a receipt.
            process.Kill(entireProcessTree: true);
        }

        process.WaitForExit();

        lock (gate)
        {
            if (timedOut)
            {
                var minutes = limit.TotalMinutes.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                output.AppendLine("timed out after " + minutes + " minutes");
                return new ProcessResult(-1, output.ToString(), stdOut.ToString());
            }

            return new ProcessResult(process.ExitCode, output.ToString(), stdOut.ToString());
        }
    }
}

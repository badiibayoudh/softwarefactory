
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Factory;

internal sealed record CommandResult(int ExitCode, string Output, string Error, bool Truncated, bool TimedOut = false);

internal static class ProcessRunner
{
    public static async Task<CommandResult> Run(string executable, IEnumerable<string> arguments, string? directory,
        TimeSpan timeout, CancellationToken cancellation, int outputLimit = 64 * 1024,
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        if (directory is not null) info.WorkingDirectory = directory;
        if (environment is not null)
            foreach (var (name, value) in environment)
                if (value is null) info.Environment.Remove(name);
                else info.Environment[name] = value;

        using var process = new Process { StartInfo = info };
        try { process.Start(); }
        catch (Win32Exception) { throw new PlanException("tool_unavailable", $"Cannot start {Path.GetFileName(executable)}."); }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(timeout);
        bool timedOut = false;
        var output = Read(process.StandardOutput, outputLimit, deadline.Token);
        var error = Read(process.StandardError, outputLimit, deadline.Token);
        try
        {
            await Task.WhenAll(process.WaitForExitAsync(deadline.Token), output, error);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            timedOut = true;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
        return new(timedOut ? -1 : process.ExitCode,
            output.IsCompletedSuccessfully ? output.Result.Text : "",
            error.IsCompletedSuccessfully ? error.Result.Text : "",
            output.IsCompletedSuccessfully && output.Result.Truncated || error.IsCompletedSuccessfully && error.Result.Truncated,
            timedOut);
    }

    private static async Task<(string Text, bool Truncated)> Read(StreamReader reader, int limit, CancellationToken cancellation)
    {
        var text = new StringBuilder();
        var buffer = new char[4096];
        var truncated = false;
        int count;
        try
        {
            while ((count = await reader.ReadAsync(buffer.AsMemory(), cancellation)) > 0)
            {
                var kept = Math.Min(limit - text.Length, count);
                text.Append(buffer, 0, kept);
                truncated |= kept < count;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        return (text.ToString(), truncated);
    }
}

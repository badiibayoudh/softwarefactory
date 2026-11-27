using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Factory;

internal static partial class Doctor
{
    [GeneratedRegex(@"(?<!\d)\d+\.\d+\.\d+(?:\.windows\.\d+)?\b")]
    private static partial Regex VersionPattern();

    public static async Task<IReadOnlyList<Check>> CheckAsync(LocalSettings settings, CancellationToken cancellation)
    {
        var checks = new List<Check>();
        foreach (var tool in settings.Tools)
            checks.Add(await VersionAsync(tool, cancellation));
        checks.Add(await GatewayHealth.CheckAsync(settings.Gateway, cancellation));
        return checks;
    }

    private static async Task<Check> VersionAsync(Tool tool, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        using var process = new Process();
        process.StartInfo = new(tool.Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        process.StartInfo.ArgumentList.Add(tool.VersionArgument);
        try { process.Start(); }
        catch (Win32Exception) { return new(tool.Id, false, "tool_not_available"); }
        try
        {
            using var output = process.StandardOutput;
            var buffer = new char[512];
            var count = await output.ReadBlockAsync(buffer.AsMemory(), deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            var version = VersionPattern().Match(new string(buffer, 0, count)).Value;
            if (process.ExitCode != 0 || version.Length == 0) return new(tool.Id, false, "version_unverified");
            if (tool.PinnedVersion is { } pin && version != pin) return new(tool.Id, false, "version_mismatch", version);
            return new(tool.Id, true, "ok", version);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return new(tool.Id, false, "version_timeout");
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
        }
    }
}


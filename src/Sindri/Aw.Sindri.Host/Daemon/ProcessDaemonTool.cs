using System.ComponentModel;
using System.Diagnostics;

namespace Aw.Sindri.Host.Daemon;

/// <summary>The real <see cref="DaemonTool"/>: starts the tool with an argument list (no shell) and reads both streams.</summary>
internal static class ProcessDaemonTool
{
    internal static async Task<DaemonToolResult> Run(string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return new DaemonToolResult(-1, string.Empty, $"{file} didn't start");
            }

            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return new DaemonToolResult(process.ExitCode, (await output.ConfigureAwait(false)).Trim(), (await error.ConfigureAwait(false)).Trim());
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return new DaemonToolResult(-1, string.Empty, $"{file} didn't start: {e.Message}");
        }
    }
}

using System.ComponentModel;
using System.Diagnostics;

namespace Aw.Sindri.Host.Daemon;

/// <summary>The real <see cref="DaemonTool"/>: starts the tool with an argument list (no shell) and reads both streams.</summary>
internal static class ProcessDaemonTool
{
    /// <summary>The tool runner over the host's child-process factory.</summary>
    /// <param name="startChild">Makes the start info with the child environment applied (Composition.StartChild).</param>
    /// <returns>The runner.</returns>
    internal static DaemonTool Over(Func<string, IEnumerable<string>?, ProcessStartInfo> startChild) =>
        (file, arguments, cancellationToken) => Run(startChild(file, arguments), file, cancellationToken);

    private static async Task<DaemonToolResult> Run(ProcessStartInfo start, string file, CancellationToken cancellationToken)
    {
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;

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

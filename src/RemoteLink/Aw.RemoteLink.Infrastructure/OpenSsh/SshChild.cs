using System.ComponentModel;
using System.Diagnostics;

namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>Starts the ssh program. It gets this process's environment (the person's agent socket is in there) and its arguments as a list.</summary>
internal static class SshChild
{
    /// <summary>Starts ssh. Its input is a pipe that stays open until the caller closes it or this process ends.</summary>
    /// <returns>The process, or null when this computer has no ssh program.</returns>
    internal static Process? Start(IReadOnlyList<string> arguments, string program = "ssh")
    {
        var start = new ProcessStartInfo(program, arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        try
        {
            return Process.Start(start);
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    /// <summary>Runs ssh to its end. A cancel ends this ssh, and only this one.</summary>
    internal static async Task<(int Exit, string Out, string Error)> Run(IReadOnlyList<string> arguments, CancellationToken cancellationToken, string program = "ssh")
    {
        using var running = Start(arguments, program);
        if (running is null)
        {
            return (-1, string.Empty, "this computer has no 'ssh' program");
        }

        try
        {
            running.StandardInput.Close();
            var written = running.StandardOutput.ReadToEndAsync(cancellationToken);
            var said = running.StandardError.ReadToEndAsync(cancellationToken);
            await running.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return (running.ExitCode, await written.ConfigureAwait(false), await said.ConfigureAwait(false));
        }
        finally
        {
            Kill(running);
        }
    }

    /// <summary>Ends a process this class started. The object stands for that one process, so a number the system gave to another program is never hit.</summary>
    internal static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
        catch (Exception gone) when (gone is InvalidOperationException or Win32Exception)
        {
            // It ended by itself in between.
        }
    }
}

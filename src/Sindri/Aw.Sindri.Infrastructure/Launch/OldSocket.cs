using System.ComponentModel;
using System.Diagnostics;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What still runs on the socket every home shared before issue 5792. It only lists: nothing on that socket is ever stopped from here.</summary>
internal static class OldSocket
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);

    /// <summary>The session names on the old socket.</summary>
    /// <param name="tmuxTmpDir">TMUX_TMPDIR, or null for tmux's own.</param>
    /// <returns>The names; empty when there is no server or tmux can't be asked.</returns>
    internal static IReadOnlyList<string> Sessions(string? tmuxTmpDir)
    {
        var start = ChildEnvironment.Start("tmux", ["-L", TmuxHostOptions.DefaultSocket, "list-sessions", "-F", "#{session_name}"]);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        _ = start.Environment.Remove("TMUX");
        if (tmuxTmpDir is not null)
        {
            start.Environment["TMUX_TMPDIR"] = tmuxTmpDir;
        }

        try
        {
            using var process = Process.Start(start) ?? throw new Win32Exception("tmux did not start");
            if (!process.WaitForExit(_budget))
            {
                process.Kill();
                return [];
            }

            // why: read after the exit: a list of session names fits the pipe, and a client that hung on a full one is killed above
            return process.ExitCode == 0 ? process.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return [];
        }
    }
}

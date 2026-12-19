namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>Builds the command that makes one session its own process group and records the group id where the watchdog reads it (macOS, SB-9c; the counterpart of <see cref="SystemdScopeArgv"/>). Pure.</summary>
internal static class ProcessGroupScopeArgv
{
    /// <summary>Builds the whole command.</summary>
    /// <param name="pgroupsDirectory">The folder of the group files (<see cref="ProcessGroupFiles.Directory"/>).</param>
    /// <param name="unit">The unit: the launch id.</param>
    /// <param name="inner">The command to run (the sandbox-exec command).</param>
    /// <returns>The argv.</returns>
    internal static IReadOnlyList<string> Start(string pgroupsDirectory, string unit, IReadOnlyList<string> inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        var file = ProcessGroupFiles.PgidPath(pgroupsDirectory, unit) ?? throw new ArgumentException("the unit is not a file name", nameof(unit));
        // why: Launcher runs 'sindri session wrap' as the tmux pane leader, so the confined child is a plain child process (not a session leader); ExecScope.MacScript calls setpgid(0, 0), writes the group id atomically, and transfers /dev/tty foreground when owned.
        return ["/usr/bin/perl", "-e", ExecScope.MacScript, file, .. inner];
    }

    /// <summary>Removes the unit's group id file left by an earlier start, then builds the command: if this start fails before it writes its own, a stale id must not name an unrelated group.</summary>
    /// <param name="pgroupsDirectory">The folder of the group files (<see cref="ProcessGroupFiles.Directory"/>).</param>
    /// <param name="unit">The unit: the launch id.</param>
    /// <param name="inner">The command to run (the sandbox-exec command).</param>
    /// <returns>The argv.</returns>
    internal static IReadOnlyList<string> Prepare(string pgroupsDirectory, string unit, IReadOnlyList<string> inner)
    {
        var argv = Start(pgroupsDirectory, unit, inner);
        ProcessGroupFiles.Remove(pgroupsDirectory, unit);
        return argv;
    }
}

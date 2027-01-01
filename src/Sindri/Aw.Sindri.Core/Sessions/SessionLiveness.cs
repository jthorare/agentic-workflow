using System.Globalization;

namespace Aw.Sindri.Core.Sessions;

/// <summary>Whether a session record's process is still the same process (collector spec CO5).</summary>
public static class SessionLiveness
{
    /// <summary>True when a record's <paramref name="procStart"/> equals the live process's start ticks.</summary>
    /// <param name="procStart">The record's 'procStart', which Claude stores as a JSON string: the stat start ticks on Linux, ps's lstart text (UTC) on macOS.</param>
    /// <param name="actualTicks">The process's start ticks (stat field 22 on Linux, the start's epoch seconds on macOS).</param>
    /// <returns>False for a missing, unparsable or different value: a recycled pid must not show a ghost.</returns>
    public static bool Matches(string? procStart, long actualTicks) =>
        (long.TryParse(procStart, NumberStyles.None, CultureInfo.InvariantCulture, out var recorded) ? recorded : PsStartTime.ToEpochSeconds(procStart)) == actualTicks;

    /// <summary>True when <paramref name="process"/> is the agent the hook's state file names: the same pid and the same start ticks. The one rule for "this state file's agent still runs": the collector joins a process to its hook file with it, and agent_bind tells a live session's file from a dead one's with it.</summary>
    /// <param name="file">The state file.</param>
    /// <param name="process">A process of the table.</param>
    /// <returns>False for another pid, other start ticks (a recycled pid) and a file that records no agent pid.</returns>
    public static bool Runs(FleetStateFile file, ProcessEntry process)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(process);
        return file.AgentPid == process.Pid && file.AgentStartTicks == process.StartTicks;
    }

    /// <summary>
    /// The state file of the launch session <paramref name="session"/> that <paramref name="process"/> runs, for a hook that couldn't read its agent's pid (a sandboxed launch, #7564). A file with a pid
    /// is <see cref="Runs"/>'s alone. An ended file, and one written before the process started (an earlier run of a resumed session), is not this process's; neither is any file where the start's wall-clock time is unknown.
    /// </summary>
    /// <param name="files">State files of the process's agent.</param>
    /// <param name="process">A process of the launch.</param>
    /// <param name="session">The session id Sindri gave the launch.</param>
    /// <returns>The file, or null.</returns>
    public static FleetStateFile? Launched(IEnumerable<FleetStateFile> files, ProcessEntry process, Ids.SessionId session)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(process);
        return process.StartedAt is { } started
            ? files.FirstOrDefault(f =>
                f.Session.Equals(session) && f.AgentPid is null && f.AgentStartTicks is null && f.State != HookState.Ended && f.At >= started)
            : null;
    }

    /// <summary>
    /// The state file of the session <paramref name="process"/> runs now. One process can own several files: '/new' in Codex starts a session in the same process, and Codex has no SessionEnd, so the
    /// replaced session's file stays 'idle'. The newest file is the running one; an ended file counts only when the process has no other.
    /// </summary>
    /// <param name="files">State files of any process.</param>
    /// <param name="process">A process of the table.</param>
    /// <returns>The file, or null when none names the process.</returns>
    public static FleetStateFile? Current(IEnumerable<FleetStateFile> files, ProcessEntry process)
    {
        ArgumentNullException.ThrowIfNull(files);
        return files.Where(f => Runs(f, process)).OrderBy(static f => f.State == HookState.Ended).ThenByDescending(static f => f.At).FirstOrDefault();
    }
}

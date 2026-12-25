namespace Aw.Sindri.Core.Sessions;

/// <summary>Whether a process still runs the session a person saw, checked right before Stop signals it (#3023).</summary>
public static class SessionStopRules
{
    /// <summary>
    /// False when <paramref name="process"/> now holds another session than <paramref name="reference"/>: Claude's own record decides, else the newest
    /// hook file of the process. A process that neither of them names is left to the pid and start-time check.
    /// </summary>
    public static bool StillRuns(SessionRef reference, ProcessEntry process, IReadOnlyList<ClaudeRecord> records, IReadOnlyList<FleetStateFile> hooks)
    {
        ArgumentNullException.ThrowIfNull(process);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(hooks);
        var recorded = records.FirstOrDefault(r => r.Pid == process.Pid && SessionLiveness.Matches(r.ProcStart, process.StartTicks))?.Session;
        var held = recorded ?? SessionLiveness.Current(hooks.Where(h => h.Provider.Equals(reference.Provider)), process)?.Session;
        return held is not { } id || id.Equals(reference.Id);
    }
}

namespace Aw.Sindri.Core.Launch;

/// <summary>The agent's own process, as a stop of one agent needs it (issue 7150). A process is named by its id and its start time, so a later process under the same id is never touched.</summary>
public interface IAgentProcesses
{
    /// <summary>The commands the agent still runs in shells of its own, oldest first; null when the processes can't be read. Untrusted text, not scrubbed.</summary>
    /// <param name="pid">The agent's process id.</param>
    /// <param name="startTicks">Its start time, as the session collector gives it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The commands.</returns>
    public IReadOnlyList<string>? Commands(int pid, long startTicks, CancellationToken cancellationToken);

    /// <summary>Whether the agent runs now.</summary>
    /// <param name="pid">The agent's process id.</param>
    /// <param name="startTicks">Its start time.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True while that very process runs.</returns>
    public bool Runs(int pid, long startTicks, CancellationToken cancellationToken);

    /// <summary>Asks the agent to end by itself (SIGTERM). It does nothing to a process that is gone.</summary>
    /// <param name="pid">The agent's process id.</param>
    /// <param name="startTicks">Its start time.</param>
    /// <param name="cancellationToken">Cancels the read before the signal.</param>
    public void AskToEnd(int pid, long startTicks, CancellationToken cancellationToken);
}

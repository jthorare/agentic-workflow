namespace Aw.Sindri.Core.Tunnel;

/// <summary>The recorded processes of the tunnels: this keeper, another keeper, an ssh one of them started. Nothing is ever found by name or pattern.</summary>
public interface ITunnelProcesses
{
    /// <summary>This process.</summary>
    /// <returns>Its pid and start time.</returns>
    public ProcessMark Self();

    /// <summary>Whether the recorded process still runs: the pid is alive and started when the record says.</summary>
    /// <param name="mark">The recorded process.</param>
    /// <returns>True while it runs.</returns>
    public bool Alive(ProcessMark mark);

    /// <summary>Asks the recorded process to end (SIGTERM). A pid that now belongs to another process is left alone.</summary>
    /// <param name="mark">The recorded process.</param>
    /// <returns>True when the signal was sent.</returns>
    public bool Stop(ProcessMark mark);
}

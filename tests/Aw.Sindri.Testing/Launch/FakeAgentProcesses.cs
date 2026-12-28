using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Testing.Launch;

/// <summary>Agents' processes in memory. Asking one to end ends it, unless <see cref="Ignores"/> is set.</summary>
public sealed class FakeAgentProcesses : IAgentProcesses
{
    private readonly Dictionary<int, long> _running = [];
    private readonly List<int> _asked = [];

    /// <summary>What every agent runs; null for a process list that can't be read.</summary>
    public IReadOnlyList<string>? Running { get; set; } = [];

    /// <summary>When true, an agent that is asked to end goes on.</summary>
    public bool Ignores { get; set; }

    /// <summary>The agents asked to end, in order.</summary>
    public IReadOnlyList<int> Asked => _asked;

    /// <summary>Starts a process.</summary>
    /// <param name="pid">Its id.</param>
    /// <param name="startTicks">Its start time.</param>
    public void Start(int pid, long startTicks) => _running[pid] = startTicks;

    /// <summary>Ends a process from outside.</summary>
    /// <param name="pid">Its id.</param>
    public void End(int pid) => _running.Remove(pid);

    /// <inheritdoc/>
    public IReadOnlyList<string>? Commands(int pid, long startTicks, CancellationToken cancellationToken) => Running is null ? null : Runs(pid, startTicks, cancellationToken) ? Running : [];

    /// <inheritdoc/>
    public bool Runs(int pid, long startTicks, CancellationToken cancellationToken) => _running.TryGetValue(pid, out var started) && started == startTicks;

    /// <inheritdoc/>
    public void AskToEnd(int pid, long startTicks, CancellationToken cancellationToken)
    {
        if (Runs(pid, startTicks, cancellationToken))
        {
            _asked.Add(pid);
            _ = !Ignores && _running.Remove(pid);
        }
    }
}

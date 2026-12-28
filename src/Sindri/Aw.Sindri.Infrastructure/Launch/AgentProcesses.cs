using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary><see cref="IAgentProcesses"/> over this user's processes. An agent runs each command in a shell of its own, a direct child; its MCP servers are no shells.</summary>
internal sealed class AgentProcesses(ISessionProcesses processes) : IAgentProcesses
{
    private const int SigTerm = 15;   // the same number on macOS and Linux

    /// <inheritdoc/>
    public IReadOnlyList<string>? Commands(int pid, long startTicks, CancellationToken cancellationToken)
    {
        if (processes.Table(cancellationToken) is not { } table)
        {
            return null;
        }

        if (!table.Any(p => p.Pid == pid && p.Started == startTicks))
        {
            return [];
        }

        return [.. table.Where(p => p.ParentPid == pid).OrderBy(static p => p.Started)
            .Select(p => processes.CommandLine(p.Pid, cancellationToken) is { } line ? AgentShellCommand.Of(line) : null)
            .OfType<string>()];
    }

    /// <inheritdoc/>
    public bool Runs(int pid, long startTicks, CancellationToken cancellationToken) =>
        pid > 1 && processes.One(pid, cancellationToken) is { } now && now.Started == startTicks;

    /// <inheritdoc/>
    public void AskToEnd(int pid, long startTicks, CancellationToken cancellationToken)
    {
        if (Runs(pid, startTicks, cancellationToken))
        {
            processes.Signal(pid, SigTerm);
        }
    }
}

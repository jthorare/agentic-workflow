using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>The real processes, but the test's own listener looks as one of another user does: the port is open and nobody can say by which process.</summary>
/// <param name="real">The processes of this computer.</param>
internal sealed class OtherUsersListener(IWorkshopProcesses real) : IWorkshopProcesses
{
    private int _hidden;

    internal int Hidden => Volatile.Read(ref _hidden);

    public string Boot => real.Boot;

    public IReadOnlyList<WorkshopProcess>? Read(string run) => real.Read(run);

    public long? Started(int pid) => real.Started(pid);

    public IReadOnlyList<WorkshopListener> Listeners(int port)
    {
        var listeners = real.Listeners(port);
        if (listeners.Any(static l => l.Pids.Contains(Environment.ProcessId)))
        {
            _ = Interlocked.Increment(ref _hidden);
        }

        return [.. listeners.Select(static l => l.Pids.Contains(Environment.ProcessId) ? new WorkshopListener([], Name: null, l.Address) : l)];
    }

    public bool Signal(WorkshopProcess process, int signal) => real.Signal(process, signal);
}

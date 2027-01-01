using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>The real processes, but once armed the next look at a port sees a stranger on it, as a look can in the middle of a server's restart.</summary>
/// <param name="real">The processes of this computer.</param>
internal sealed class OddOnce(IWorkshopProcesses real) : IWorkshopProcesses
{
    private int _armed;
    private int _after;

    public string Boot => real.Boot;

    /// <summary>Gets how many looks came after the odd one.</summary>
    internal int LooksAfter => Math.Max(0, Volatile.Read(ref _after) - 1);

    internal void Arm() => Volatile.Write(ref _armed, 1);

    public IReadOnlyList<WorkshopProcess>? Read(string run) => real.Read(run);

    public long? Started(int pid) => real.Started(pid);

    public IReadOnlyList<WorkshopListener> Listeners(int port)
    {
        if (Volatile.Read(ref _armed) == 0)
        {
            return real.Listeners(port);
        }

        return Interlocked.Increment(ref _after) == 1 ? [new WorkshopListener([1], "stranger")] : real.Listeners(port);
    }

    public bool Signal(WorkshopProcess process, int signal) => real.Signal(process, signal);
}

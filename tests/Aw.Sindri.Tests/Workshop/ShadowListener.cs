using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>The real processes, but some looks at a port see a listener that no process owns, as a look does while another process of this program is being started.</summary>
/// <param name="real">The processes of this computer.</param>
/// <param name="shadowed">Whether a look sees it, by the port and how many looks came before.</param>
internal sealed class ShadowListener(IWorkshopProcesses real, Func<int, int, bool> shadowed) : IWorkshopProcesses
{
    private readonly Lock _gate = new();
    private readonly List<int> _looked = [];

    public string Boot => real.Boot;

    /// <summary>Gets the ports that were looked at, each once, in the order of the first look.</summary>
    internal IReadOnlyList<int> Ports
    {
        get
        {
            lock (_gate)
            {
                return [.. _looked.Distinct()];
            }
        }
    }

    public IReadOnlyList<WorkshopProcess>? Read(string run) => real.Read(run);

    public long? Started(int pid) => real.Started(pid);

    public IReadOnlyList<WorkshopListener> Listeners(int port)
    {
        int before;
        lock (_gate)
        {
            before = _looked.Count;
            _looked.Add(port);
        }

        return shadowed(port, before) ? [new WorkshopListener([], Name: null)] : real.Listeners(port);
    }

    public bool Signal(WorkshopProcess process, int signal) => real.Signal(process, signal);
}

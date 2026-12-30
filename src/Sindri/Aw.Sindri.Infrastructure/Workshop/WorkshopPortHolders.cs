using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Who has a server's port: another program, or the run itself, and then at which address.</summary>
/// <param name="processes">The processes of this computer.</param>
internal sealed class WorkshopPortHolders(IWorkshopProcesses processes)
{
    /// <summary>Right before the server starts nobody may listen on its port.</summary>
    /// <param name="port">The port.</param>
    /// <returns>Who does, as a sentence, or null.</returns>
    internal string? Before(int port) => processes.Listeners(port) is [var first, ..] ? Taken(port, first) : null;

    /// <summary>After the start only the run's own processes may. A listener of another user is let through, for example a container's, because it wasn't there before; but its answers don't count.</summary>
    /// <param name="port">The port.</param>
    /// <param name="run">The run's id.</param>
    /// <param name="recorded">The processes the run started.</param>
    /// <returns>Who listens.</returns>
    internal WorkshopPortView After(int port, string run, IReadOnlyList<WorkshopRunProcess> recorded)
    {
        var listeners = processes.Listeners(port);
        if (listeners.Count == 0 || processes.Read(run) is not { } all)
        {
            return WorkshopPortView.None;
        }

        var own = WorkshopFamily.Of(all, recorded, Environment.ProcessId).Select(static p => p.Pid).ToHashSet();
        var others = listeners.Where(l => !l.Pids.Any(own.Contains)).ToList();
        if (others.FirstOrDefault(static l => l.Pids.Count > 0) is { } other)
        {
            return new WorkshopPortView(Address: null, Taken(port, other));
        }

        // A wildcard reported for our own process already rules this server out, even when another address has no known owner.
        if (listeners.Any(l => l.Address is { } address && !IPAddress.IsLoopback(address) && l.Pids.Any(own.Contains)))
        {
            return Exposed();
        }

        if (others.Count > 0 || WorkshopAnswers.Open(port) is not { } open)
        {
            return WorkshopPortView.None;   // nobody can tell whose program that is
        }

        return open.All(IPAddress.IsLoopback)
            ? new WorkshopPortView(listeners.Select(static l => l.Address).OfType<IPAddress>().OrderBy(static a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault(), Problem: null)
            : Exposed();
    }

    private static WorkshopPortView Exposed() => new(Address: null, "it listens for other computers too, not only for this one (fix: let it listen on 127.0.0.1 or localhost)");

    private static string Taken(int port, WorkshopListener by) => string.Create(CultureInfo.InvariantCulture, $"its port {port} is taken by {by.Words()}");
}

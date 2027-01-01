using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Who has a server's port: another program, or the run itself, and then at which address.</summary>
/// <param name="processes">The processes of this computer.</param>
internal sealed class WorkshopPortHolders(IWorkshopProcesses processes)
{
    private static readonly WorkshopPortView _exposed = new(Address: null, "it listens for other computers too, not only for this one (fix: let it listen on 127.0.0.1 or localhost)");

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

        // A specific non-loopback interface address (not wildcard 0.0.0.0 / ::) is rejected.
        // Wildcard binds (0.0.0.0 / ::) are accepted and probed on loopback (127.0.0.1 / ::1), matching Clawban's worlds_probe.
        if (listeners.Any(l => l.Address is { } address && !IsAllowedBind(address) && l.Pids.Any(own.Contains)))
        {
            return _exposed;
        }

        return others.Count > 0 ? WorkshopPortView.None : ConfirmLoopback(port, listeners);
    }

    private static WorkshopPortView ConfirmLoopback(int port, IReadOnlyList<WorkshopListener> listeners)
    {
        if (WorkshopAnswers.Open(port) is not { } open)
        {
            return WorkshopPortView.None;
        }

        return open.All(IsAllowedBind)
            ? new WorkshopPortView(SelectLoopbackAddress(listeners), Problem: null)
            : _exposed;
    }

    private static bool IsAllowedBind(IPAddress address) =>
        IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any);

    private static IPAddress? SelectLoopbackAddress(IReadOnlyList<WorkshopListener> listeners) =>
        listeners
            .Select(static l => l.Address)
            .OfType<IPAddress>()
            .Select(static a => a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any) ? IPAddress.Loopback : a)
            .OrderBy(static a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
            .FirstOrDefault();

    private static string Taken(int port, WorkshopListener by) => string.Create(CultureInfo.InvariantCulture, $"its port {port} is taken by {by.Words()}");
}

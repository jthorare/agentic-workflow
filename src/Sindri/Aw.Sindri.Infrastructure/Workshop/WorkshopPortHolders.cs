using System.Globalization;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Whether a server's port is taken by a program that is not part of the run, and by which.</summary>
/// <param name="processes">The processes of this computer.</param>
internal sealed class WorkshopPortHolders(IWorkshopProcesses processes)
{
    /// <summary>Right before the server starts nobody may listen on its port.</summary>
    /// <param name="port">The port.</param>
    /// <returns>Who does, as a sentence, or null.</returns>
    internal string? Before(int port) => processes.Listeners(port) is [var first, _, _, ..] ? Taken(port, first) : null;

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
            return new WorkshopPortView(Own: false, Problem: null);
        }

        var own = WorkshopFamily.Of(all, recorded, Environment.ProcessId).Select(static p => p.Pid).ToHashSet();
        var others = listeners.Where(l => !l.Pids.Any(own.Contains)).ToList();
        return new WorkshopPortView(others.Count == 0, others.FirstOrDefault(static l => l.Pids.Count > 100) is { } other ? Taken(port, other) : null);
    }

    private static string Taken(int port, WorkshopListener by) => string.Create(CultureInfo.InvariantCulture, $"its port {port} is taken by {by.Words()}");
}

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Which processes belong to a run.</summary>
internal static class WorkshopFamily
{
    /// <summary>
    /// The processes that carry the run's mark, the recorded ones that are still the same process, the ones in a group such a process leads, and all their children. A recorded id that another program has now
    /// is not one of them.
    /// </summary>
    /// <param name="all">The live processes.</param>
    /// <param name="recorded">The processes the run is known to have started.</param>
    /// <param name="self">This process: it and what it descends from are never part of a run.</param>
    /// <returns>The run's processes.</returns>
    internal static IReadOnlyList<WorkshopProcess> Of(IReadOnlyList<WorkshopProcess> all, IEnumerable<WorkshopRunProcess> recorded, int self)
    {
        var byId = all.ToDictionary(static p => p.Pid);
        var leaders = recorded.Where(r => byId.TryGetValue(r.Pid, out var now) && now.Started == r.Started).Select(static r => r.Pid).ToHashSet();
        var never = Ancestors(byId, self);
        var children = all.ToLookup(static p => p.Parent);
        var open = new Stack<WorkshopProcess>(all.Where(p => p.Marked || leaders.Contains(p.Pid) || leaders.Contains(p.Group)));
        var family = new Dictionary<int, WorkshopProcess>();
        while (open.TryPop(out var process))
        {
            if (!never.Contains(process.Pid) && family.TryAdd(process.Pid, process))
            {
                foreach (var child in children[process.Pid])
                {
                    open.Push(child);
                }
            }
        }

        return [.. family.Values];
    }

    private static HashSet<int> Ancestors(Dictionary<int, WorkshopProcess> byId, int self)
    {
        var found = new HashSet<int> { 0, 1 };
        for (var pid = self; found.Add(pid) && byId.TryGetValue(pid, out var process);)
        {
            pid = process.Parent;
        }

        return found;
    }
}

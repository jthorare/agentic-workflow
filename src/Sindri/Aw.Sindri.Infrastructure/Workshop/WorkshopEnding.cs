namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Ends the processes of a run: SIGTERM, then SIGKILL, and it looks again until none is left. Stop, the stop of Sindri and the start after a crash all come here.</summary>
/// <param name="processes">The processes of this computer.</param>
/// <param name="limits">How long it waits.</param>
/// <param name="clock">The time.</param>
internal sealed class WorkshopEnding(IWorkshopProcesses processes, WorkshopLimits limits, TimeProvider clock)
{
    private const int Terminate = 15;
    private const int Kill = 9;

    private static readonly TimeSpan _pause = TimeSpan.FromMilliseconds(100);

    /// <summary>Ends a run's processes.</summary>
    /// <param name="run">The run's id.</param>
    /// <param name="recorded">The processes it is known to have started.</param>
    /// <returns>True when none is left; false when some still are after the limit.</returns>
    internal async Task<bool> End(string run, IReadOnlyList<WorkshopRunProcess> recorded)
    {
        // why: a process seen once stays known, so one whose parent ends first is still found without a mark
        var known = recorded.ToHashSet();
        var asked = new HashSet<WorkshopRunProcess>();
        var began = clock.GetTimestamp();
        while (true)
        {
            var all = processes.Read(run);
            var left = all is null ? null : WorkshopFamily.Of(all, known, Environment.ProcessId);
            if (left is { Count: 0 })
            {
                return true;
            }

            var waited = clock.GetElapsedTime(began);
            if (waited >= limits.GiveUp)
            {
                return false;
            }

            foreach (var process in left ?? [])
            {
                var id = new WorkshopRunProcess(process.Pid, process.Started);
                _ = known.Add(id);
                if (waited >= limits.Grace)
                {
                    processes.Signal(process, Kill);
                }
                else if (asked.Add(id))
                {
                    processes.Signal(process, Terminate);
                }
            }

            await Task.Delay(_pause, clock).ConfigureAwait(false);
        }
    }
}

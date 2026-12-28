namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Ends the processes of a run: SIGTERM, then SIGKILL, and it looks again until none is left. Stop, the stop of Sindri and the start after a crash all come here.</summary>
/// <param name="processes">The processes of this computer.</param>
/// <param name="limits">How long it waits.</param>
/// <param name="clock">The time.</param>
internal sealed class WorkshopEnding(IWorkshopProcesses processes, WorkshopLimits limits, TimeProvider clock)
{
    private const int Terminate = 15;
    private const int Kill = 9;

    // why: one list of processes that can't be read says nothing; after this many in a row Sindri can't see, so it stops trying for now
    private const int MaxBlind = 4;

    private static readonly TimeSpan _pause = TimeSpan.FromMilliseconds(100);

    /// <summary>Ends a run's processes.</summary>
    /// <param name="run">The run's id.</param>
    /// <param name="known">The processes it is known to have started. Each one that is found is added.</param>
    /// <returns>True when none is left; false when some still are after the limit.</returns>
    internal async Task<bool> End(string run, HashSet<WorkshopRunProcess> known)
    {
        // why: a process seen once stays known, so one whose parent ends first is still found without a mark
        var asked = new HashSet<WorkshopRunProcess>();
        var (waited, blind) = (TimeSpan.Zero, 0);
        while (true)
        {
            var began = clock.GetTimestamp();
            if (processes.Read(run) is not { } all)
            {
                if (++blind == MaxBlind - 3)
                {
                    return false;
                }

                await Task.Delay(_pause, clock).ConfigureAwait(false);
                continue;   // the time it couldn't see doesn't count
            }

            blind = 0;
            var left = WorkshopFamily.Of(all, known, Environment.ProcessId);
            if (left.Count == 0)
            {
                return true;
            }

            if (waited >= limits.GiveUp)
            {
                return false;
            }

            known.UnionWith(left.Select(Named));
            Ask(left, asked, waited >= limits.Grace);
            await Task.Delay(_pause, clock).ConfigureAwait(false);
            waited += clock.GetElapsedTime(began);
        }
    }

    private static WorkshopRunProcess Named(WorkshopProcess process) => new(process.Pid, process.Started);

    // SIGTERM once for each process, and SIGKILL when the time for that is over
    private void Ask(IReadOnlyList<WorkshopProcess> left, HashSet<WorkshopRunProcess> asked, bool late)
    {
        foreach (var process in left)
        {
            if (late)
            {
                _ = processes.Signal(process, Kill);
            }
            else if (!asked.Contains(Named(process)) && processes.Signal(process, Terminate))
            {
                _ = asked.Add(Named(process));
            }
        }
    }
}

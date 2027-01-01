namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>A ready server keeps its port to itself and to this computer, also when nobody looks at the run.</summary>
internal static class WorkshopPortGuard
{
    private static readonly TimeSpan _askAgain = TimeSpan.FromMilliseconds(250);

    /// <summary>Looks at the ports of the servers until the run is over.</summary>
    /// <param name="steps">The steps of the run.</param>
    /// <param name="look">Who has a server's port now.</param>
    /// <param name="fail">Ends the run because of one server's port.</param>
    /// <param name="parts">The limits and the clock.</param>
    /// <param name="over">Cancelled when the run ends.</param>
    /// <returns>Never, before the run ends.</returns>
    internal static async Task Watch(IReadOnlyList<WorkshopLiveStep> steps, Func<WorkshopLiveStep, WorkshopPortView> look, Action<WorkshopLiveStep, string> fail, WorkshopRunParts parts, CancellationToken over)
    {
        while (true)
        {
            await Task.Delay(parts.Limits.Watch, parts.Clock, over).ConfigureAwait(false);
            foreach (var step in steps.Where(static s => s.Port is not null))
            {
                if (look(step).Problem is null)
                {
                    continue;
                }

                await Task.Delay(_askAgain, parts.Clock, over).ConfigureAwait(false);   // a server that restarts can be seen halfway
                if (look(step).Problem is { } wrong)
                {
                    fail(step, wrong);
                }
            }
        }
    }
}

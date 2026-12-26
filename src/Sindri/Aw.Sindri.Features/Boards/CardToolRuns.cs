using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>A run that a running agent of the card asked for is a tool of that agent and works under its seat (issue 6774).</summary>
internal static class CardToolRuns
{
    /// <summary>Whether the run, or a run that started it, was asked for by an agent that still runs.</summary>
    internal static bool Is(string? run, Func<string, string?> triggerOf, IReadOnlyList<LaunchRow> launches)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (; run is not null && seen.Add(run); run = CardBoundRun.StartedBy(triggerOf(run)))
        {
            if (CardBoundRun.AskedBy(triggerOf(run)) is { } asker && Lives(asker, launches))
            {
                return true;
            }
        }

        return false;
    }

    // the asking launch, or one that continues its conversation
    private static bool Lives(LaunchId asker, IReadOnlyList<LaunchRow> launches) =>
        launches.FirstOrDefault(l => l.Id == asker) is { } row
        && launches.Any(l => l.Live && (l.Id == asker || (row.SessionId is { } session && l.SessionId == session)));
}

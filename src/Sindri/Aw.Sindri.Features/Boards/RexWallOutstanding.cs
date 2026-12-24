using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which moves of a board's Rex Wall are still not undone, folded from its <c lang="text">rex.wall.synced</c> events in ledger order (issue 5537).</summary>
internal static class RexWallOutstanding
{
    /// <summary>Event code of the record written before a sync moves any window.</summary>
    internal const string MovingCode = "moving";

    /// <summary>Event code of the record a restore writes for the moves it undid.</summary>
    internal const string RestoredCode = "restored";

    /// <summary>The moves that still need a restore: the first recorded origin of each block, minus every block a later restore undid.</summary>
    /// <param name="events">The board's <c lang="text">rex.wall.synced</c> payloads, oldest first.</param>
    /// <returns>The moves, in the order they were first recorded.</returns>
    internal static IReadOnlyList<RexWallMove> Fold(IEnumerable<RexWallSynced> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var open = new List<RexWallMove>();
        foreach (var recorded in events)
        {
            foreach (var move in recorded.Moved ?? [])
            {
                if (string.Equals(recorded.Code, RestoredCode, StringComparison.Ordinal))
                {
                    _ = open.RemoveAll(m => string.Equals(m.Block, move.Block, StringComparison.Ordinal));
                }
                else if (!open.Exists(m => string.Equals(m.Block, move.Block, StringComparison.Ordinal)))
                {
                    open.Add(move);
                }
            }
        }

        return open;
    }
}

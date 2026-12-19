using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads a board's Rex Wall moves from the ledger (issue 5537): the windows its syncs moved out of other sessions and no restore has undone.</summary>
internal sealed class RexWallMoveLog(ILedgerStore ledger, EventFactory events)
{
    private const int PageSize = 500;
    private const int TailWindow = 100_000;

    internal async ValueTask<Result<IReadOnlyList<RexWallMove>>> Outstanding(string board, CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var found = new List<RexWallSynced>();
        var cursor = Math.Max(0, head.Value - TailWindow);
        while (true)
        {
            var page = await ledger.ReadAfter(cursor, PageSize, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            if (page.Value.Count == 0)
            {
                return RexWallOutstanding.Fold(found).ToList();
            }

            foreach (var recorded in page.Value.Where(static e => string.Equals(e.Envelope.Type, EventTypes.RexWallSynced, StringComparison.Ordinal)))
            {
                var payload = events.Payload<RexWallSynced>(recorded);
                if (!payload.IsError && string.Equals(payload.Value.Target, board, StringComparison.Ordinal))
                {
                    found.Add(payload.Value);
                }
            }

            cursor = page.Value[^1].Sequence;
        }
    }
}

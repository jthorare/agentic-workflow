using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

internal sealed partial class BoardCards
{
    public ValueTask<Result<Unit>> RecordMerge(BoardCardMerged merged, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(merged);
        return Once(EventTypes.BoardCardMerged, merged, merged.Card, merged.Pr, merged.Head, cancellationToken);
    }

    public ValueTask<Result<Unit>> RecordUnansweredMerge(BoardCardMergeUnanswered asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asked);
        return Once(EventTypes.BoardCardMergeUnanswered, asked, asked.Card, asked.Pr, asked.Head, cancellationToken);
    }

    // why: one event of a type for one head, however often it is told
    private async ValueTask<Result<Unit>> Once<TPayload>(string type, TPayload payload, BoardCardId card, string pr, string head, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        var entry = events.Entry(type, payload, $"{type}:{card.Value}:{Hash(pr)}:{head}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}

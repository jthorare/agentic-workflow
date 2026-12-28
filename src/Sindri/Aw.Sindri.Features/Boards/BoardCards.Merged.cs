using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

internal sealed partial class BoardCards : ICardMergeCards
{
    public ValueTask<Result<Unit>> RecordMerge(BoardCardMerged merged, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(merged);
        return Once(EventTypes.BoardCardMerged, merged, HeadKey(merged.Card, merged.Pr, merged.Head), cancellationToken);
    }

    public ValueTask<Result<Unit>> RecordUnansweredMerge(BoardCardMergeUnanswered asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asked);
        return Once(EventTypes.BoardCardMergeUnanswered, asked, HeadKey(asked.Card, asked.Pr, asked.Head), cancellationToken);
    }

    // why: one event of a type for one head, however often it is told
    private static string HeadKey(BoardCardId card, string pr, string head) => $"{card.Value}:{Hash(pr)}:{head}";

    private async ValueTask<Result<Unit>> Once<TPayload>(string type, TPayload payload, string key, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        var entry = events.Entry(type, payload, $"{type}:{key}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}

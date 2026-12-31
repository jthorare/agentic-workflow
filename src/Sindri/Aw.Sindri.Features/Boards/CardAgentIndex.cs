using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which card each linked session belongs to, read again only when the cards' history changed.</summary>
internal sealed class CardAgentIndex
{
    private const string SessionTarget = nameof(BoardCardLinkKind.Session) + ":";

    private readonly KeptViewRead<FrozenDictionary<string, BoardCardId>> _cards = new(ViewNames.BoardCardHistory, Fresh);

    /// <summary>The card of each session id.</summary>
    internal ValueTask<Result<FrozenDictionary<string, BoardCardId>>> Read(IViewReader views, CancellationToken cancellationToken) => _cards.Read(views, cancellationToken);

    private static async ValueTask<Result<FrozenDictionary<string, BoardCardId>>> Fresh(IViewReader views, CancellationToken cancellationToken)
    {
        var history = await views.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var cards = new Dictionary<string, BoardCardId>(StringComparer.Ordinal);
        foreach (var line in history.Value.Where(static l => l.IsHold() && l.Target?.StartsWith(SessionTarget, StringComparison.OrdinalIgnoreCase) == true).OrderBy(static l => l.Sequence))
        {
            cards[LaunchReference.Session(line.Target!)] = line.Card;   // why: the filter above
        }

        return cards.ToFrozenDictionary(StringComparer.Ordinal);
    }
}

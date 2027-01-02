using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>The card's stay in its column from what the board records: the last time it was added, moved, reopened or put back.</summary>
[AwService(AwServiceLifetime.Singleton, typeof(ICardColumnEntry))]
internal sealed class CardHistoryEntries : ICardColumnEntry
{
    public ValueTask<Result<CardColumnEntry>> Current(BoardCardDetail card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        var entered = card.History.Where(static l => l.Change is BoardCardChange.Added or BoardCardChange.Moved or BoardCardChange.Reopened or BoardCardChange.Restored)
            .Select(static l => l.Sequence).DefaultIfEmpty(0).Max();
        return ValueTask.FromResult(Results.Success(new CardColumnEntry(card.Card.Column, entered)));
    }
}

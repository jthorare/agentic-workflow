using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Testing.Recheck;

/// <summary>In-memory <see cref="IRecheckCards"/>.</summary>
public sealed class FakeRecheckCards : IRecheckCards
{
    private readonly Dictionary<BoardCardId, BoardCardRow> _cards = [];

    /// <summary>Stores or replaces a card row.</summary>
    /// <param name="row">The row.</param>
    public void Put(BoardCardRow row) => _cards[row.Id] = row;

    /// <summary>Removes a card.</summary>
    /// <param name="card">The card.</param>
    public void Remove(BoardCardId card) => _cards.Remove(card);

    /// <inheritdoc/>
    public ValueTask<Result<BoardCardRow?>> Read(BoardCardId card, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(_cards.TryGetValue(card, out var row) ? row : null));
}

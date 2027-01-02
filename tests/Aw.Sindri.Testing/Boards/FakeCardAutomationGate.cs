using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Testing.Boards;

/// <summary>The in-memory <see cref="ICardAutomationGate"/>: one lock per card over the cards a test put in it. Passes <see cref="CardAutomationGateContract"/>.</summary>
public sealed class FakeCardAutomationGate : ICardAutomationGate
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, BoardCardRow> _cards = new(StringComparer.Ordinal);

    /// <summary>Gets or sets an error <see cref="Automated"/> answers with before it reads a card (the views are behind); null reads the card.</summary>
    public Error? Fault { get; set; }

    /// <summary>Adds a card, or replaces the one with its id: what the next check reads.</summary>
    /// <param name="card">The card.</param>
    public void Put(BoardCardRow card)
    {
        ArgumentNullException.ThrowIfNull(card);
        _cards[card.Id.Value] = card;
    }

    /// <inheritdoc/>
    public async ValueTask<Result<T>> Automated<T>(BoardCardId card, Func<BoardCardRow, CancellationToken, ValueTask<Result<T>>> act, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var held = _locks.GetOrAdd(card.Value, static _ => new SemaphoreSlim(1, 1));
        await held.WaitAsync(cancellationToken);
        try
        {
            if (Fault is { } fault)
            {
                return fault;
            }

            if (!_cards.TryGetValue(card.Value, out var row))
            {
                return SindriErrors.CardNotFound.With($"No card {card.Value}");
            }

            return row.HandsOff ? SindriErrors.CardHandsOff.With($"The card {card.Value} is hands-off") : await act(row, cancellationToken);
        }
        finally
        {
            _ = held.Release();
        }
    }

    /// <inheritdoc/>
    public async ValueTask<Result<T>> Owner<T>(BoardCardId card, Func<CancellationToken, ValueTask<Result<T>>> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        var held = _locks.GetOrAdd(card.Value, static _ => new SemaphoreSlim(1, 1));
        await held.WaitAsync(cancellationToken);
        try
        {
            return await write(cancellationToken);
        }
        finally
        {
            _ = held.Release();
        }
    }
}

using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Testing.Boards;

/// <summary>The in-memory <see cref="IBoardWakePort"/>: the pull requests a test gave a card. Passes <see cref="BoardWakePortContract"/>.</summary>
public sealed class FakeBoardWakePort : IBoardWakePort
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, (BoardCardId Card, BoardWakeCase Seed)> _cards = new(StringComparer.Ordinal);
    private readonly List<BoardWakeAsk> _asked = [];

    /// <summary>Gets every call, in order.</summary>
    public IReadOnlyList<BoardWakeAsk> Asked
    {
        get
        {
            lock (_gate)
            {
                return [.. _asked];
            }
        }
    }

    /// <summary>Gets or sets how many of the next calls answer that nobody can be woken yet.</summary>
    public int BusyFor { get; set; }

    /// <summary>Gives a pull request a card.</summary>
    /// <param name="pr">The pull request ('owner/repo#42').</param>
    /// <param name="card">The card.</param>
    /// <param name="seed">What the card looks like.</param>
    public void Put(string pr, BoardCardId card, BoardWakeCase seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        lock (_gate)
        {
            _cards[pr] = (card, seed);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<BoardWoken>> Wake(BoardWakeAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        lock (_gate)
        {
            _asked.Add(ask);
            if (BusyFor > 0)
            {
                BusyFor--;
                return ValueTask.FromResult<Result<BoardWoken>>(new BoardWoken(BoardWakeBranch.Skip, Card: null, "a reviewer reads the code") { AskAgain = true });
            }

            return ValueTask.FromResult<Result<BoardWoken>>(_cards.TryGetValue(ask.Pr, out var held)
                ? new BoardWoken(Branch(held.Seed), held.Card, "the test's card")
                : new BoardWoken(BoardWakeBranch.Skip, Card: null, "no card holds it"));
        }
    }

    private static BoardWakeBranch Branch(BoardWakeCase seed) => seed switch
    {
        { HandsOff: true } => BoardWakeBranch.Skip,
        { AgentRunning: true } => BoardWakeBranch.Told,
        _ => BoardWakeBranch.Start,
    };
}

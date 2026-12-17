using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Testing.Boards;

/// <summary>The in-memory <see cref="IBoardSettlePort"/>: the cards a test put in it, each with one worktree. Passes <see cref="BoardSettlePortContract"/>.</summary>
public sealed class FakeBoardSettlePort : IBoardSettlePort
{
    /// <summary>The last column of every card's board.</summary>
    public const string LastColumn = "Done";

    private readonly Lock _gate = new();
    private readonly Dictionary<BoardCardId, (BoardSettleCase Seed, bool Settled)> _cards = [];
    private readonly List<(WorkflowRunId Run, BoardCardId Card)> _asked = [];

    /// <summary>Gets every call, in order, with the run that made it.</summary>
    public IReadOnlyList<(WorkflowRunId Run, BoardCardId Card)> Asked
    {
        get
        {
            lock (_gate)
            {
                return [.. _asked];
            }
        }
    }

    /// <summary>Adds a card that is not settled yet.</summary>
    /// <param name="card">The card.</param>
    /// <param name="seed">What its PR, its worktree and its run look like.</param>
    public void Put(BoardCardId card, BoardSettleCase seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        lock (_gate)
        {
            _cards[card] = (seed, Settled: false);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _asked.Add((run, card));
            if (!_cards.TryGetValue(card, out var held))
            {
                return ValueTask.FromResult<Result<BoardSettled>>(SindriErrors.CardNotFound.With($"No card {card.Value}"));
            }

            if (Refusal(held.Seed) is { } refused)
            {
                return ValueTask.FromResult<Result<BoardSettled>>(refused);
            }

            _cards[card] = held with { Settled = true };
            return ValueTask.FromResult<Result<BoardSettled>>(new BoardSettled(card, LastColumn, held.Settled ? [] : ["wt_000000000001"], !held.Settled));
        }
    }

    private static Error? Refusal(BoardSettleCase seed) => seed switch
    {
        { HandsOff: true } => SindriErrors.CardHandsOff.With("the card is hands-off"),
        { Authorized: false } => SindriErrors.AuthRefused.With("the run may not settle the card"),
        { Merged: false } => SindriErrors.GraphBlockFailed.With("no stored record says the PR merged"),
        { Dirty: true } => SindriErrors.WorktreeDirty.With("the worktree has changes"),
        _ => null,
    };
}

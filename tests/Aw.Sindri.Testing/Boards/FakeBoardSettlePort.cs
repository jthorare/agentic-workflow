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
    private readonly Dictionary<BoardCardId, (BoardSettleCase Seed, bool Settled, string? PrimaryPr)> _cards = [];
    private readonly List<(WorkflowRunId Run, BoardCardId Card)> _asked = [];
    private readonly List<(WorkflowRunId Run, string Pr)> _askedByPr = [];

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

    /// <summary>Gets every PR-lookup call, in order, with the run that made it.</summary>
    public IReadOnlyList<(WorkflowRunId Run, string Pr)> AskedByPr
    {
        get
        {
            lock (_gate)
            {
                return [.. _askedByPr];
            }
        }
    }

    /// <summary>Adds a card that is not settled yet.</summary>
    /// <param name="card">The card.</param>
    /// <param name="seed">What its PR, its worktree and its run look like.</param>
    public void Put(BoardCardId card, BoardSettleCase seed) => Put(card, seed, primaryPr: null);

    /// <summary>Adds a card that is not settled yet, optionally bound to a primary PR.</summary>
    /// <param name="card">The card.</param>
    /// <param name="seed">What its PR, its worktree and its run look like.</param>
    /// <param name="primaryPr">The card's primary PR ('owner/repo#N'), or null.</param>
    public void Put(BoardCardId card, BoardSettleCase seed, string? primaryPr)
    {
        ArgumentNullException.ThrowIfNull(seed);
        lock (_gate)
        {
            _cards[card] = (seed, Settled: false, primaryPr);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _asked.Add((run, card));
            return ValueTask.FromResult(SettleLocked(card));
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<BoardSettled?>> SettleByPr(WorkflowRunId run, string pr, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _askedByPr.Add((run, pr));
            foreach (var (cardId, entry) in _cards)
            {
                if (entry.PrimaryPr is { } bound && string.Equals(bound, pr, StringComparison.OrdinalIgnoreCase))
                {
                    var settled = SettleLocked(cardId);
                    return ValueTask.FromResult<Result<BoardSettled?>>(settled.IsError ? settled.Error : settled.Value);
                }
            }

            return ValueTask.FromResult(Results.Success<BoardSettled?>(value: null));
        }
    }

    private Result<BoardSettled> SettleLocked(BoardCardId card)
    {
        if (!_cards.TryGetValue(card, out var held))
        {
            return SindriErrors.CardNotFound.With($"No card {card.Value}");
        }

        if (Refusal(held.Seed) is { } refused)
        {
            return refused;
        }

        if (held.Seed.Note is { } note)
        {
            return new BoardSettled(card, "Backlog", [], Changed: false) { Note = note };
        }

        _cards[card] = held with { Settled = true };
        return new BoardSettled(card, LastColumn, held.Settled || held.Seed.Dirty ? [] : ["wt_000000000001"], !held.Settled)
        {
            Kept = held.Seed.Dirty ? ["/trees/api has changes and was left as it is"] : [],
        };
    }

    private static Error? Refusal(BoardSettleCase seed) => seed switch
    {
        { HandsOff: true } => SindriErrors.CardHandsOff.With("the card is hands-off"),
        { Authorized: false } => SindriErrors.AuthRefused.With("the run may not settle the card"),
        { Merged: false } => SindriErrors.GraphBlockFailed.With("no stored record says the PR merged"),
        _ => null,
    };
}

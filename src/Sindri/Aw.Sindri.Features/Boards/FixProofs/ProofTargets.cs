using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Finds a card's open pull request and its live head.</summary>
/// <param name="cards">The cards.</param>
/// <param name="views">The boards.</param>
/// <param name="pulls">The forge.</param>
internal sealed class ProofTargets(IBoardCards cards, IBoardViewReader views, IPullRequests pulls)
{
    /// <summary>The card's pull request.</summary>
    /// <param name="typed">The card's id as it was given.</param>
    /// <param name="head">The commit that must be its live head, or null for whatever it is.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The target, or SND-PROOF-007 when the pull request has another head.</returns>
    internal async ValueTask<Result<ProofTarget>> Find(string? typed, string? head, CancellationToken cancellationToken)
    {
        if (head is not null && !FixProof.IsCommit(head))
        {
            return SindriErrors.ProofHeadMismatch.With("A proof needs the whole commit hash of the pull request's head");
        }

        var card = await ProofCards.Find(cards, typed, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Value.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value is null)
        {
            return board.IsError ? board.Error : SindriErrors.BoardNotFound.With($"No board {card.Value.Board.Value}");
        }

        return await Live(card.Value, board.Value, head, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ProofTarget>> Live(BoardCardRow card, BoardRow board, string? head, CancellationToken cancellationToken)
    {
        if (card.PrimaryPr is not { } primary || !BoardPr.TryParse(primary, out var repo, out var number))
        {
            return SindriErrors.ProofHeadMismatch.With(
                "The card has no pull request to prove (fix: sindri board card link <card> --pr <owner/name#n> --primary)");
        }

        var pull = await pulls.Get(PrWaitBlock.LinkOf(primary), cancellationToken).ConfigureAwait(false);
        if (pull.IsError)
        {
            return pull.Error;
        }

        if (pull.Value.State != PullState.Open)
        {
            return SindriErrors.ProofHeadMismatch.With($"{primary} is not open, so there is nothing to prove before a merge");
        }

        var live = pull.Value.HeadSha.ToLowerInvariant();
        return head is null || string.Equals(head, live, StringComparison.OrdinalIgnoreCase)
            ? new ProofTarget(card, board, repo, number, live) { BaseBranch = pull.Value.Base, BaseSha = pull.Value.BaseSha }
            : SindriErrors.ProofHeadMismatch.With($"The live head of {primary} is {live}, not {head} (fix: run the proof on the live head)");
    }
}

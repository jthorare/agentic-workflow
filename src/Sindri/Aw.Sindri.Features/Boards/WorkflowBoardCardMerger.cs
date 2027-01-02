using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// 'board_card_merge'. Every merge needs a workflow the owner turned on, a passing proof at the head and a finished review of the head. Then either the owner said yes in this run,
/// or the board lets a proven card merge without a question and Sindri ran the board's own proof command.
/// </summary>
/// <param name="authority">Whether the owner turned the workflow on.</param>
/// <param name="approval">The owner's yes.</param>
/// <param name="views">The card and its board.</param>
/// <param name="callers">The merge is recorded as the workflow service's.</param>
/// <param name="merges">Looks at the pull request and merges it.</param>
/// <param name="clock">When it was allowed.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class WorkflowBoardCardMerger(
    OwnerWorkflowAuthority authority, WorkflowMergeApproval approval, IBoardViewReader views,
    ICallerContextAccessor callers, MergeCardService merges, TimeProvider clock)
{
    // the checks that say no; every other error means Sindri could not look or doesn't know what became of the merge
    private static readonly HashSet<string> _holds = new(
        [SindriErrors.AuthRefused.Code, SindriErrors.MergeHeadMoved.Code, SindriErrors.MergeReviewHeld.Code,
            SindriErrors.MergeNotReady.Code, SindriErrors.MergeQuestionOpen.Code, SindriErrors.CardHandsOff.Code],
        StringComparer.Ordinal);

    /// <summary>Merges, or says why not.</summary>
    /// <param name="merge">What to merge.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <returns>What happened.</returns>
    internal async ValueTask<Result<BoardCardMergedResult>> Merge(BoardCardToMerge merge, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(merge);
        var merged = await Checked(merge, cancellationToken).ConfigureAwait(false);
        return merged.IsSuccess ? new BoardCardMergedResult(Merged: true, merged.Value.Pull, merged.Value.Head, merged.Value.AllowedBy.Actor, string.Empty)
            : _holds.Contains(merged.Error.Code) ? new BoardCardMergedResult(Merged: false, string.Empty, merge.Head, string.Empty, merged.Error.Message)
            : merged.Error;
    }

    private async ValueTask<Result<MergeCardResponse>> Checked(BoardCardToMerge merge, CancellationToken cancellationToken)
    {
        var allowed = await authority.Allowed(merge.Run, BoardCardMergeBlock.TypeName, cancellationToken).ConfigureAwait(false);
        if (allowed.IsError)
        {
            return allowed.Error;
        }

        var by = merge.ApprovalNode is { } node
            ? (await Approved(merge, node, cancellationToken).ConfigureAwait(false)).Map(static who => (How: MergeAllowance.WorkflowApproved, Who: who))
            : (await BoardAllows(merge, cancellationToken).ConfigureAwait(false))
                .Map(static _ => (How: MergeAllowance.WorkflowProven, Who: WorkflowBoardCardMover.Actor));
        if (by.IsError)
        {
            return by.Error;
        }

        using var entered = callers.EnterService("workflow");
        var ask = new WorkflowMergeAsk(merge.Card, merge.Head,
            new MergeAllowedBy(by.Value.How, by.Value.Who, clock.GetUtcNow()),
            card => Proven(card, merge.Head, automatic: merge.ApprovalNode is null));
        return await merges.ForWorkflow(ask, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<string>> Approved(BoardCardToMerge merge, NodeId node, CancellationToken cancellationToken)
    {
        var asks = await authority.Asks(merge.Run, node, cancellationToken).ConfigureAwait(false);
        return asks.IsError ? asks.Error : await approval.By(merge, node, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> BoardAllows(BoardCardToMerge merge, CancellationToken cancellationToken)
    {
        var card = await views.Get<BoardCardRow>(ViewNames.BoardCards, merge.Card.Value, cancellationToken).ConfigureAwait(false);
        if (card.IsError || card.Value is null)
        {
            return card.IsError ? card.Error : SindriErrors.CardNotFound.With($"No card {merge.Card.Value}");
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Value.Board.Value, cancellationToken).ConfigureAwait(false);
        return board.IsError ? board.Error
            : board.Value is { AutoMergeProven: true } ? Unit.Value
            : SindriErrors.AuthRefused.With(
                "the board does not merge proven cards by itself (fix: ask with an ask_owner step and name it in 'approvalNode', "
                + $"or run: sindri board settings {card.Value.Board.Value} --auto-merge-proven on)");
    }

    private static Result<Unit> Proven(BoardCardRow card, string head, bool automatic) =>
        card.ProofSummary is not { } proof ? SindriErrors.MergeNotReady.With("The card has no proof; nothing was merged")
        : proof.MergeProblem(head, automatic) is { } problem ? SindriErrors.MergeNotReady.With($"The card is not proven: {problem}; nothing was merged")
        : Unit.Value;
}

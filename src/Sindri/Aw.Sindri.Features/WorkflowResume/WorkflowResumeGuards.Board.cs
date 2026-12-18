using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.WorkflowResume;

internal sealed partial class WorkflowResumeGuards
{
    private async ValueTask<Result<BoardCardRow?>> ResolveAndCheckCard(WorkflowRun run, BoardCardId? explicitCard, long? expectedCardVersion, CancellationToken cancellationToken)
    {
        var resolved = explicitCard is { } cardId
            ? await ExplicitCard(cardId, cancellationToken).ConfigureAwait(false)
            : await LinkedCard(run.ItemId, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        return ValidateCard(resolved.Value, expectedCardVersion);
    }

    private async ValueTask<Result<BoardCardRow?>> ExplicitCard(BoardCardId cardId, CancellationToken cancellationToken)
    {
        var found = await views.Get<BoardCardRow>(ViewNames.BoardCards, cardId.Value, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        return found.Value is null
            ? SindriErrors.GraphResumeCardPaused.With($"board card '{cardId.Value}' no longer exists; nothing was sent and prior evidence was preserved")
            : found.Value;
    }

    private async ValueTask<Result<BoardCardRow?>> LinkedCard(ItemId? itemId, CancellationToken cancellationToken)
    {
        if (itemId is not { } id)
        {
            return (BoardCardRow?)null;
        }

        var item = await views.Get<ItemRow>(ViewNames.Items, id.Value, cancellationToken).ConfigureAwait(false);
        if (item.IsError || item.Value?.Alias is not { } alias)
        {
            return item.IsError ? item.Error : (BoardCardRow?)null;
        }

        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        return cards.IsError
            ? cards.Error
            : cards.Value.FirstOrDefault(c => string.Equals(c.IssueKey, alias.Value, StringComparison.Ordinal));
    }

    private static Result<BoardCardRow?> ValidateCard(BoardCardRow? card, long? expectedCardVersion)
    {
        if (card is null)
        {
            return expectedCardVersion is not null
                ? SindriErrors.GraphResumeCardPaused.With("no linked board card was found for the expected card version; reload and retry")
                : (BoardCardRow?)null;
        }

        if (card.HandsOff)
        {
            return SindriErrors.GraphResumeCardPaused.With($"card '{card.Id.Value}' ('{card.Title}') is paused (hands-off); unpause the card before resuming");
        }

        return expectedCardVersion is { } version && card.Version != version
            ? SindriErrors.GraphResumeCardPaused.With($"card '{card.Id.Value}' moved from v{version.ToString(CultureInfo.InvariantCulture)} to v{card.Version.ToString(CultureInfo.InvariantCulture)}; reload the card and retry")
            : card;
    }

    private async ValueTask<Error?> BranchProblem(string expectedBranch, WorktreeId? explicitWorktree, BoardCardRow? card, CancellationToken cancellationToken)
    {
        var resolved = await ResolveWorktree(explicitWorktree, card, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        if (resolved.Value is not { } worktree)
        {
            return SindriErrors.GraphResumeBranchChanged.With($"expected branch '{expectedBranch}', but no tracked worktree is attached anymore; nothing was sent and prior evidence was preserved");
        }

        var live = await branchReader.CurrentBranch(worktree, cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        return string.Equals(live.Value, expectedBranch, StringComparison.Ordinal)
            ? null
            : SindriErrors.GraphResumeBranchChanged.With($"branch changed from '{expectedBranch}' to '{live.Value ?? "detached"}'; switch back or re-verify before resuming");
    }

    private async ValueTask<Result<WorktreeRow?>> ResolveWorktree(WorktreeId? explicitWorktree, BoardCardRow? card, CancellationToken cancellationToken)
    {
        if (explicitWorktree is { } wtId)
        {
            return await views.Get<WorktreeRow>(ViewNames.Worktrees, wtId.Value, cancellationToken).ConfigureAwait(false);
        }

        if (card is null)
        {
            return (WorktreeRow?)null;
        }

        var all = await views.List<WorktreeRow>(ViewNames.Worktrees, cancellationToken).ConfigureAwait(false);
        return all.IsError ? all.Error : all.Value.FirstOrDefault(w => w.Card == card.Id);
    }
}

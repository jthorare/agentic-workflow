using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.WorkflowResume;

internal sealed partial class WorkflowResumeGuards
{
    private async ValueTask<Result<BoardCardRow?>> ResolveAndCheckCard(WorkflowRun run, BoardCardId? explicitCard, long? expectedCardVersion, CancellationToken cancellationToken)
    {
        var boundCard = TriggerCardId(run.Trigger);
        if (explicitCard is { } requested && boundCard is { } bound && requested != bound)
        {
            return SindriErrors.GraphResumeCardPaused.With($"run '{run.Id.Value}' is bound to board card '{bound.Value}', not '{requested.Value}'; reload the card and retry");
        }

        var cardId = boundCard ?? explicitCard;
        var resolved = cardId is { } id
            ? await ExplicitCard(id, cancellationToken).ConfigureAwait(false)
            : await LinkedCard(run.ItemId, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        return ValidateCard(resolved.Value, expectedCardVersion);
    }

    private static BoardCardId? TriggerCardId(string? triggerJson)
    {
        if (CardBoundRun.CardOf(triggerJson) is { } bound)
        {
            return bound;
        }

        if (string.IsNullOrWhiteSpace(triggerJson))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(triggerJson) is JsonObject root
                ? ReadCardId((root["original"] as JsonObject)?["payload"] as JsonObject)
                : null;
        }
        catch (JsonException)   // boundary: non-JSON trigger carries no cardId
        {
            return null;
        }
    }

    private static BoardCardId? ReadCardId(JsonObject? payload) =>
        payload?["cardId"] is JsonValue value
        && value.GetValueKind() == JsonValueKind.String
        && BoardCardId.TryFrom(value.GetValue<string>().Trim(), out var id)
            ? id
            : null;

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

        var cards = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.IssueKey, alias.Value, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        return await Preferred(cards.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardCardRow?>> Preferred(IReadOnlyList<BoardCardRow> cards, CancellationToken cancellationToken)
    {
        // why: main prefers a live card over a removed one; a hands-off live card stops the resume whichever board it is on
        var ordered = cards.OrderBy(static c => c.Removed).ToList();
        if (ordered.FirstOrDefault(static c => c.HandsOff && !c.Removed) is { } paused)
        {
            return paused;
        }

        foreach (var card in ordered.Where(static c => !c.Removed))
        {
            var board = await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
            if (board.IsError)
            {
                return board.Error;
            }

            // why: an assigned-to-me card mirrors Linear; its copy on another board is the one a run is about
            if (board.Value?.Assignee is null)
            {
                return card;
            }
        }

        return ordered.FirstOrDefault();
    }

    private static Result<BoardCardRow?> ValidateCard(BoardCardRow? card, long? expectedCardVersion)
    {
        if (card is null)
        {
            return expectedCardVersion is not null
                ? SindriErrors.GraphResumeCardPaused.With("no linked board card was found for the expected card version; reload and retry")
                : (BoardCardRow?)null;
        }

        if (card.Removed)
        {
            return SindriErrors.GraphResumeCardPaused.With($"card '{card.Id.Value}' ('{card.Title}') was removed from its board; restore it before resuming");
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
        if (all.IsError)
        {
            return all.Error;
        }

        var active = all.Value
            .Where(w => w.Card == card.Id && !w.Reclaimable)
            .OrderByDescending(static w => w.CreatedAt)
            .ThenBy(static w => w.Id.Value, StringComparer.Ordinal)
            .FirstOrDefault();
        return active ?? all.Value.FirstOrDefault(w => w.Card == card.Id);
    }
}

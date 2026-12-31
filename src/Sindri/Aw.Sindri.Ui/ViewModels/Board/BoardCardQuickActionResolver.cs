using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Pure column-aware resolver for Clawban-style Quick Actions on stored board cards.</summary>
internal static partial class BoardCardQuickActionResolver
{
    internal const string DraftsDefaultWorkflow = "stage-drafts-review-3x";
    internal const string InReviewDefaultWorkflow = "stage-in-review-champion";
    internal const string DoneDefaultWorkflow = "stage-done-merge-gate";
    internal const string FixCiWorkflow = "fix-ci";
    internal const string AddressReviewWorkflow = "address-review";

    private static readonly string[] _todoNames = ["To Do", "Todo"];
    private static readonly string[] _inProgressNames = ["In Progress", "Doing", "Active"];

    /// <summary>Resolves the 1-click primary Quick Action for a stored card in its current column.</summary>
    /// <param name="card">The board card.</param>
    /// <param name="context">The board's columns, bindings, and active workflows.</param>
    /// <returns>The resolved primary action, or null for pinned cards or when no primary action applies. A card with an open question offers no move.</returns>
    internal static BoardCardQuickAction? ResolvePrimary(BoardCardViewModel card, BoardCardQuickActionContext context)
    {
        if (!card.IsDraggable)
        {
            return null;
        }

        return FinishColumn(card, context.Columns) is { } finish ? MoveAction($"Move to {finish}", finish) : ResolveUnfinished(card, context);
    }

    private static BoardCardQuickAction? ResolveUnfinished(BoardCardViewModel card, BoardCardQuickActionContext context)
    {
        // why: an agent that ended is brought back before the work moves anywhere (issue 6774)
        if (ResumesFirst(card, context.Columns))
        {
            return ResolveEnded(card);
        }

        var boundSlug = ActiveEnterWorkflow(card.Column, context.Bindings);
        if (card.IsPrMerged && IsFinished(card, context.Columns))
        {
            return ResolveDonePrimary(card, boundSlug, context);
        }

        var nextColumn = NextOffer(card, context.Columns);
        var primary = card.Column switch
        {
            var col when IsBacklog(col) => ResolveBacklogPrimary(boundSlug, nextColumn),
            var col when IsTodo(col) => ResolveTodoPrimary(boundSlug, nextColumn),
            var col when IsInProgress(col) => ResolveInProgressPrimary(boundSlug, nextColumn),
            var col when IsDrafts(col) => ResolveDraftsPrimary(boundSlug, context, nextColumn),
            var col when IsInReview(col) => ResolveInReviewPrimary(boundSlug, context, nextColumn),
            var col when BoardColumnViewModel.IsDoneName(col) => ResolveDonePrimary(card, boundSlug, context),
            _ => boundSlug.Length > 0 ? RunAction("Run", boundSlug) : nextColumn is not null ? MoveAction($"Move to {nextColumn}", nextColumn) : null,
        };

        // why: the question is what moves the work on, so no move stands in front of it (issue 6351); the menu keeps them
        if (card.HasWaitingQuestion)
        {
            return primary?.Kind == BoardCardQuickActionKind.MoveToColumn ? null : primary;
        }

        return OffersStart(card, primary, context.Columns)
            ? new BoardCardQuickAction(BoardCardQuickActionKind.Wake, Labels.RailStart, Labels.RailStartBody)
            : primary;
    }

    // why: a button the opened card would refuse is not offered; the card says what to do instead (issue 6887)
    private static BoardCardQuickAction? ResolveEnded(BoardCardViewModel card)
    {
        if (card.ResumeRefusal is not null)
        {
            return null;
        }

        return card.ConversationLost
            ? new BoardCardQuickAction(BoardCardQuickActionKind.Wake, Labels.RailStart, Labels.RailLostBody)
            : new BoardCardQuickAction(BoardCardQuickActionKind.Wake, Labels.RailResume, Labels.RailResumeBody);
    }

    // why: a card with no agent is started before anybody moves it; a button that only moves never says Start (issue 6086)
    private static bool OffersStart(BoardCardViewModel card, BoardCardQuickAction? primary, IReadOnlyList<string> columns) =>
        primary?.Kind is null or BoardCardQuickActionKind.MoveToColumn && !card.HasAgent && !card.IsPrOnly && !card.IsSessionOnly
        && !card.IsPrMerged && !IsFinished(card, columns);

    /// <summary>Resolves the secondary dropdown menu actions for a stored card.</summary>
    /// <param name="card">The board card.</param>
    /// <param name="context">The board's columns, bindings, and active workflows.</param>
    /// <returns>Ordered menu entries, empty for pinned cards.</returns>
    internal static IReadOnlyList<BoardCardQuickAction> ResolveMenu(BoardCardViewModel card, BoardCardQuickActionContext context)
    {
        if (!card.IsDraggable)
        {
            return [];
        }

        var items = new List<BoardCardQuickAction>();
        var boundSlug = ActiveEnterWorkflow(card.Column, context.Bindings);

        AddAdvanceMenuItem(items, card, context.Columns);
        AddResumeMenuItem(items, card, context.Columns);
        AddWorkflowMenuItems(items, card.Column, boundSlug);
        AddHandsOffMenuItem(items, card);
        AddIssueMenuItem(items, card);
        AddRexMenuItem(items, card);
        AddRemoveMenuItem(items, card);
        return items;
    }

    private static BoardCardQuickAction? ResolveBacklogPrimary(string boundSlug, string? nextColumn) =>
        boundSlug.Length > 0
            ? RunAction("Start Design", boundSlug)
            : nextColumn is not null
                ? MoveAction($"Move to {nextColumn}", nextColumn)
                : null;

    private static BoardCardQuickAction? ResolveTodoPrimary(string boundSlug, string? nextColumn) =>
        boundSlug.Length > 0
            ? RunAction("Design", boundSlug)
            : nextColumn is not null
                ? MoveAction($"Move to {nextColumn}", nextColumn)
                : null;

    private static BoardCardQuickAction? ResolveInProgressPrimary(string boundSlug, string? nextColumn) =>
        boundSlug.Length > 0
            ? RunAction("Build", boundSlug)
            : nextColumn is not null
                ? MoveAction($"Move to {nextColumn}", nextColumn)
                : null;

    private static BoardCardQuickAction? ResolveDraftsPrimary(string boundSlug, BoardCardQuickActionContext context, string? nextColumn)
    {
        if (nextColumn is not null)
        {
            return MoveAction($"Move to {nextColumn}", nextColumn);
        }

        if (boundSlug.Length > 0)
        {
            return RunAction("Review", boundSlug);
        }

        return context.ActiveWorkflows.Contains(DraftsDefaultWorkflow)
            ? RunAction("Review", DraftsDefaultWorkflow)
            : null;
    }

    private static BoardCardQuickAction? ResolveInReviewPrimary(string boundSlug, BoardCardQuickActionContext context, string? nextColumn)
    {
        if (nextColumn is not null)
        {
            return MoveAction($"Move to {nextColumn}", nextColumn);
        }

        if (boundSlug.Length > 0)
        {
            return RunAction("Champion", boundSlug);
        }

        return context.ActiveWorkflows.Contains(InReviewDefaultWorkflow)
            ? RunAction("Champion", InReviewDefaultWorkflow)
            : null;
    }

    private static BoardCardQuickAction? ResolveDonePrimary(BoardCardViewModel card, string boundSlug, BoardCardQuickActionContext context)
    {
        // why: only an open PR is on the card, so without one there is nothing to merge: it merged, closed, or the card never had one (issue 5951)
        if (card.HasPr && boundSlug.Length > 0)
        {
            return RunAction("Merge", boundSlug);
        }

        if (card.HasPr && context.ActiveWorkflows.Contains(DoneDefaultWorkflow))
        {
            return RunAction("Merge", DoneDefaultWorkflow);
        }

        return card.CanOpenLink
            ? new BoardCardQuickAction(BoardCardQuickActionKind.OpenLink, Labels.BoardOpenPr, Labels.BoardOpenOnGithub)
            : null;
    }

    private static void AddAdvanceMenuItem(List<BoardCardQuickAction> items, BoardCardViewModel card, IReadOnlyList<string> columns)
    {
        if (MenuColumn(card, columns) is { } target && !string.Equals(target, card.Column, StringComparison.OrdinalIgnoreCase))
        {
            items.Add(MoveAction($"Move to {target}", target));
        }
    }

    private static void AddWorkflowMenuItems(List<BoardCardQuickAction> items, string column, string boundSlug)
    {
        if (boundSlug.Length > 0)
        {
            items.Add(RunAction(Labels.BoardQuickActionRunColumnWorkflow, boundSlug));
        }

        if (IsDrafts(column))
        {
            items.Add(RunAction("Fix CI", FixCiWorkflow));
            if (!string.Equals(boundSlug, DraftsDefaultWorkflow, StringComparison.OrdinalIgnoreCase))
            {
                items.Add(RunAction("Run Review", boundSlug.Length > 0 ? boundSlug : DraftsDefaultWorkflow));
            }
        }
        else if (IsInReview(column))
        {
            items.Add(RunAction("Address Review", AddressReviewWorkflow));
            if (!string.Equals(boundSlug, InReviewDefaultWorkflow, StringComparison.OrdinalIgnoreCase))
            {
                items.Add(RunAction("Run Champion", boundSlug.Length > 0 ? boundSlug : InReviewDefaultWorkflow));
            }
        }
    }

    private static void AddHandsOffMenuItem(List<BoardCardQuickAction> items, BoardCardViewModel card)
    {
        if (card.IsHandsOff)
        {
            items.Add(new BoardCardQuickAction(
                BoardCardQuickActionKind.ToggleHandsOff,
                Labels.BoardQuickActionResumeAutomation,
                "Turn Hands-off off to resume Sindri automation for this card",
                HandsOffValue: false));
            return;
        }

        items.Add(new BoardCardQuickAction(
            BoardCardQuickActionKind.ToggleHandsOff,
            Labels.BoardQuickActionPauseAutomation,
            "Turn Hands-off on to pause Sindri automation for this card",
            HandsOffValue: true));
    }

    private static void AddRexMenuItem(List<BoardCardQuickAction> items, BoardCardViewModel card)
    {
        if (card.CanOpenInRex)
        {
            items.Add(new BoardCardQuickAction(
                BoardCardQuickActionKind.OpenInRex,
                Labels.BoardOpenInRex,
                $"Focus Rex block {card.RexBlock}"));
        }
    }

    // a PR-only card isn't stored, so there is nothing to remove
    private static void AddRemoveMenuItem(List<BoardCardQuickAction> items, BoardCardViewModel card)
    {
        if (!card.IsPrOnly)
        {
            items.Add(new BoardCardQuickAction(BoardCardQuickActionKind.RemoveFromBoard, Labels.BoardRemoveCard, Labels.BoardRemoveCardTip));
        }
    }

    private static BoardCardQuickAction RunAction(string label, string slug) =>
        new(BoardCardQuickActionKind.RunWorkflow, label, $"Run {slug}", WorkflowSlug: slug);

    /// <summary>A move of the card to a column.</summary>
    /// <param name="label">The words on the button.</param>
    /// <param name="targetColumn">The column.</param>
    /// <returns>The action.</returns>
    internal static BoardCardQuickAction MoveAction(string label, string targetColumn) =>
        new(BoardCardQuickActionKind.MoveToColumn, label, $"Move to {targetColumn}", TargetColumn: targetColumn);

    private static string ActiveEnterWorkflow(string column, IReadOnlyList<BoardBindingRowView> bindings)
    {
        var match = bindings.FirstOrDefault(b =>
            !b.Disabled
            && !b.Paused
            && string.Equals(b.Column, column, StringComparison.OrdinalIgnoreCase)
            && string.Equals(b.Event, "enter", StringComparison.OrdinalIgnoreCase));
        return match is null ? string.Empty : BoardText.Clean(match.Workflow);
    }

    // why: a run that did not do the work offers no next column from where it ran; the menu still moves the card, and there the next column is offered again
    private static string? NextOffer(BoardCardViewModel card, IReadOnlyList<string> columns) => card.HoldsNextColumn ? null : NextColumn(card.Column, columns);

    private static string? NextColumn(string column, IReadOnlyList<string> columns)
    {
        for (var i = 0; i < columns.Count - 1; i++)
        {
            if (string.Equals(columns[i], column, StringComparison.OrdinalIgnoreCase))
            {
                return columns[i + 1];
            }
        }

        return null;
    }

    private static bool IsBacklog(string column) => string.Equals(column, "Backlog", StringComparison.OrdinalIgnoreCase);

    private static bool IsTodo(string column) => _todoNames.Contains(column, StringComparer.OrdinalIgnoreCase);

    private static bool IsInProgress(string column) => _inProgressNames.Contains(column, StringComparer.OrdinalIgnoreCase);

    private static bool IsDrafts(string column) => string.Equals(column, "Drafts", StringComparison.OrdinalIgnoreCase);

    private static bool IsInReview(string column) => string.Equals(column, "In Review", StringComparison.OrdinalIgnoreCase);
}

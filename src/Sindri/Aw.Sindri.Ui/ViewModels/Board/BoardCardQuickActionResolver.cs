using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Pure column-aware resolver for Clawban-style Quick Actions on stored board cards.</summary>
internal static class BoardCardQuickActionResolver
{
    internal const string DraftsDefaultWorkflow = "stage-drafts-review-3x";
    internal const string InReviewDefaultWorkflow = "stage-in-review-champion";
    internal const string DoneDefaultWorkflow = "stage-done-merge-gate";
    internal const string FixCiWorkflow = "fix-ci";
    internal const string AddressReviewWorkflow = "address-review";

    private static readonly string[] _todoNames = ["To Do", "Todo"];
    private static readonly string[] _inProgressNames = ["In Progress", "Doing", "Active"];
    private static readonly string[] _doneNames = ["Done", "Merged", "Shipped", "Closed"];

    /// <summary>Resolves the 1-click primary Quick Action for a stored card in its current column.</summary>
    /// <param name="card">The board card.</param>
    /// <param name="context">The board's columns, bindings, and active workflows.</param>
    /// <returns>The resolved primary action, or null for pinned cards or when no primary action applies.</returns>
    internal static BoardCardQuickAction? ResolvePrimary(BoardCardViewModel card, BoardCardQuickActionContext context)
    {
        if (!card.IsDraggable)
        {
            return null;
        }

        var boundSlug = ActiveEnterWorkflow(card.Column, context.Bindings);
        var nextColumn = NextColumn(card.Column, context.Columns);
        return card.Column switch
        {
            var col when IsBacklog(col) => ResolveBacklogPrimary(boundSlug, context.Columns, nextColumn),
            var col when IsTodo(col) => ResolveTodoPrimary(boundSlug, context.Columns, nextColumn),
            var col when IsInProgress(col) => ResolveInProgressPrimary(boundSlug, context.Columns, nextColumn),
            var col when IsDrafts(col) => ResolveDraftsPrimary(boundSlug, context, nextColumn),
            var col when IsInReview(col) => ResolveInReviewPrimary(boundSlug, context, nextColumn),
            var col when BoardColumnViewModel.IsDoneName(col) => ResolveDonePrimary(card, boundSlug, context),
            _ => boundSlug.Length > 0 ? RunAction("Run", boundSlug) : nextColumn is not null ? MoveAction($"Advance → {nextColumn}", nextColumn) : null,
        };
    }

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

        AddAdvanceMenuItem(items, card.Column, context.Columns);
        AddWorkflowMenuItems(items, card.Column, boundSlug);
        AddHandsOffMenuItem(items, card);
        AddRexMenuItem(items, card);
        return items;
    }

    private static BoardCardQuickAction? ResolveBacklogPrimary(string boundSlug, IReadOnlyList<string> columns, string? nextColumn)
    {
        if (boundSlug.Length > 0)
        {
            return RunAction("Start Design", boundSlug);
        }

        var target = FindColumn(columns, _todoNames) ?? nextColumn;
        return target is not null ? MoveAction("Start Design →", target) : null;
    }

    private static BoardCardQuickAction? ResolveTodoPrimary(string boundSlug, IReadOnlyList<string> columns, string? nextColumn)
    {
        if (boundSlug.Length > 0)
        {
            return RunAction("Design", boundSlug);
        }

        var target = FindColumn(columns, _inProgressNames) ?? nextColumn;
        return target is not null ? MoveAction("Start Build →", target) : null;
    }

    private static BoardCardQuickAction? ResolveInProgressPrimary(string boundSlug, IReadOnlyList<string> columns, string? nextColumn)
    {
        if (boundSlug.Length > 0)
        {
            return RunAction("Build", boundSlug);
        }

        var target = FindColumn(columns, "Drafts") ?? nextColumn;
        if (target is null)
        {
            return null;
        }

        var label = string.Equals(target, "Drafts", StringComparison.OrdinalIgnoreCase)
            ? "Move to Drafts →"
            : $"Move to {target} →";
        return MoveAction(label, target);
    }

    private static BoardCardQuickAction? ResolveDraftsPrimary(string boundSlug, BoardCardQuickActionContext context, string? nextColumn)
    {
        if (boundSlug.Length > 0)
        {
            return RunAction("Review", boundSlug);
        }

        if (context.ActiveWorkflows.Contains(DraftsDefaultWorkflow))
        {
            return RunAction("Review", DraftsDefaultWorkflow);
        }

        var target = FindColumn(context.Columns, "In Review") ?? nextColumn;
        return target is not null ? MoveAction($"Advance → {target}", target) : null;
    }

    private static BoardCardQuickAction? ResolveInReviewPrimary(string boundSlug, BoardCardQuickActionContext context, string? nextColumn)
    {
        if (boundSlug.Length > 0)
        {
            return RunAction("Champion", boundSlug);
        }

        if (context.ActiveWorkflows.Contains(InReviewDefaultWorkflow))
        {
            return RunAction("Champion", InReviewDefaultWorkflow);
        }

        var target = FindColumn(context.Columns, _doneNames) ?? nextColumn;
        return target is not null ? MoveAction($"Advance → {target}", target) : null;
    }

    private static BoardCardQuickAction? ResolveDonePrimary(BoardCardViewModel card, string boundSlug, BoardCardQuickActionContext context)
    {
        if (boundSlug.Length > 0)
        {
            return RunAction("Merge", boundSlug);
        }

        if (context.ActiveWorkflows.Contains(DoneDefaultWorkflow))
        {
            return RunAction("Merge", DoneDefaultWorkflow);
        }

        return card.CanOpenLink
            ? new BoardCardQuickAction(BoardCardQuickActionKind.OpenLink, Labels.BoardOpenPr, Labels.BoardOpenOnGithub)
            : null;
    }

    private static void AddAdvanceMenuItem(List<BoardCardQuickAction> items, string column, IReadOnlyList<string> columns)
    {
        var target = IsDrafts(column)
            ? FindColumn(columns, "In Review") ?? NextColumn(column, columns)
            : IsInReview(column)
                ? FindColumn(columns, _doneNames) ?? NextColumn(column, columns)
                : NextColumn(column, columns);
        if (target is not null && !string.Equals(target, column, StringComparison.OrdinalIgnoreCase))
        {
            items.Add(MoveAction($"Advance → {target}", target));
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

    private static BoardCardQuickAction RunAction(string label, string slug) =>
        new(BoardCardQuickActionKind.RunWorkflow, label, $"Run {slug}", WorkflowSlug: slug);

    private static BoardCardQuickAction MoveAction(string label, string targetColumn) =>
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

    private static string? FindColumn(IReadOnlyList<string> columns, params string[] names)
    {
        foreach (var candidate in names)
        {
            foreach (var col in columns)
            {
                if (string.Equals(col, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return col;
                }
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

using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a binding needs before it may be saved: its board, its workflow's active revision and no circle of columns (<see cref="BoardBindings"/>, continued).</summary>
internal sealed partial class BoardBindings
{
    // a binding saved while it is paused or disabled is checked when it is switched back on
    private async ValueTask<Error?> ClosedBySaving(BoardBindingRow? existing, BoardBindingId id, ResolvedBinding r, CancellationToken cancellationToken) =>
        existing is null or { Paused: false, Disabled: false }
            ? await ClosedCircle(id, r.Board.Id, r.Draft, r.Destinations, cancellationToken).ConfigureAwait(false)
            : null;

    private async ValueTask<Error?> ClosedBySwitchingOn(SetBoardBindingStateRequest request, BoardBindingRow current, CancellationToken cancellationToken) =>
        request is { Paused: false, Disabled: false } && (current.Paused || current.Disabled)
            ? await ClosedCircle(
                current.Id,
                current.Board,
                new BoardBindingDraft(current.Column, current.Event, current.ActionName, current.OutcomeDestination, current.SpecHash)
                {
                    MaxAutoEntries = current.MaxAutoEntries,
                },
                ColumnOutcomes.Destinations(current.OutcomeDestination, current.OutcomeRoutes, current.Workflow is not null),
                cancellationToken).ConfigureAwait(false)
            : null;

    // the refusal when the binding would close a circle of columns (issue 5567), or the read's own error; null when it may be saved or switched on
    private async ValueTask<Error?> ClosedCircle(BoardBindingId id, BoardId board, BoardBindingDraft binding, IReadOnlyList<string> destinations, CancellationToken cancellationToken)
    {
        if (destinations.Count == 0)
        {
            return null;
        }

        var rows = await Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, board.Value, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        return destinations.Select(to => BoardBindingCircles.Find(rows.Value, id, binding with { OutcomeDestination = to })).FirstOrDefault(static c => c is not null) is { } circle
            ? SindriErrors.BoardBindingLoop.With($"with Auto-move a card would go round for ever: {string.Join(" -> ", circle)}. Pick another outcome column, pause one of the other bindings of the circle, or give each of its columns a maxAutoEntries of 2 to 5")
            : null;
    }

    // the refusal when the column would start a workflow from its own rule and from a rule beside it, or the read's own error
    private async ValueTask<Error?> SecondWorkflow(
        BoardBindingId id, BoardId board, (string Column, string Event, bool RunsWorkflow, bool IsColumnRule) rule, CancellationToken cancellationToken)
    {
        if (!rule.RunsWorkflow || !string.Equals(rule.Event, BoardBindingRules.EventEnter, StringComparison.Ordinal))
        {
            return null;
        }

        var rows = await Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, board.Value, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        // why: two standalone rules on one column were always allowed and stay so
        return rows.Value.FirstOrDefault(b => b.Id != id && StartsOnEnter(b, rule.Column) && (rule.IsColumnRule || b.Skills is not null)) is { } other
            ? SindriErrors.InvalidInput.With($"'{rule.Column}' already runs '{other.Workflow?.Value}' when a card enters (rule {other.Id.Value}), "
                + "and a column that runs a workflow before its skills runs only that one; nothing was saved (fix: remove that rule first)")
            : null;
    }

    private static bool StartsOnEnter(BoardBindingRow binding, string column) =>
        binding is { Disabled: false, Workflow: not null }
        && string.Equals(binding.Event, BoardBindingRules.EventEnter, StringComparison.Ordinal)
        && string.Equals(binding.Column, column, StringComparison.OrdinalIgnoreCase);

    private async ValueTask<Result<ResolvedBinding>> ResolveForSave(SaveBoardBindingRequest request, CancellationToken cancellationToken)
    {
        if (request.IsColumnRule)
        {
            return await ResolveColumn(request, cancellationToken).ConfigureAwait(false);
        }

        if (request.OutcomeRoutes is { Count: > 0 })
        {
            return SindriErrors.InvalidInput.With("outcomeRoutes go with a column's skills; a workflow's rule takes outcomeDestination; nothing was saved");
        }

        if (!WorkflowSlug.TryFrom(request.Workflow ?? string.Empty, out var slug))
        {
            return SindriErrors.InvalidInput.With($"'{request.Workflow}' is not a valid workflow slug");
        }

        var board = await LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var pinned = await ResolveActiveWorkflow(slug, cancellationToken).ConfigureAwait(false);
        if (pinned.IsError)
        {
            return pinned.Error;
        }

        var validated = BoardBindingRules.Validate(board.Value, new BoardBindingDraft(request.Column, request.Event, request.ActionName, request.OutcomeDestination, pinned.Value.SpecHash) { MaxAutoEntries = request.MaxAutoEntries });
        return validated.IsError
            ? validated.Error
            : new ResolvedBinding(
                board.Value, slug, pinned.Value.Revision, pinned.Value.SpecHash, validated.Value.Column, validated.Value.Event,
                validated.Value.OutcomeDestination, Skills: null, request.MaxAutoEntries)
            { InputMap = request.InputMap };
    }

    private async ValueTask<Result<(int Revision, string SpecHash)>> ResolveActiveWorkflow(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        var wf = await FindWorkflow(slug, cancellationToken).ConfigureAwait(false);
        if (wf.IsError)
        {
            return wf.Error;
        }

        if (wf.Value.ActiveRevision is not { } activeRev)
        {
            return SindriErrors.BoardBindingStale.With($"Workflow '{slug.Value}' has no active revision; activate a revision before binding it to a board");
        }

        var rev = await workflows.GetRevision(wf.Value.Id, activeRev, cancellationToken).ConfigureAwait(false);
        return rev.IsError ? rev.Error : (activeRev, GraphJson.Hash(rev.Value.Spec));
    }

    internal async ValueTask<Result<BoardRow>> LoadBoard(string boardText, CancellationToken cancellationToken)
    {
        if (!BoardId.TryFrom(boardText, out var boardId))
        {
            return SindriErrors.InvalidInput.With($"'{boardText}' is not a valid board id");
        }

        var ready = await ViewsReady.Wait(progress, Ledger, "board wasn't read", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var board = await Views.Get<BoardRow>(ViewNames.Boards, boardId.Value, cancellationToken).ConfigureAwait(false);
        return board.IsError ? board.Error : board.Value is { Archived: false } row ? row : SindriErrors.BoardNotFound.With($"No board {boardId.Value}");
    }

    private async ValueTask<Result<WorkflowRecord>> FindWorkflow(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        return listed.Value.FirstOrDefault(w => string.Equals(w.Slug.Value, slug.Value, StringComparison.Ordinal))
            ?? (Result<WorkflowRecord>)SindriErrors.GraphNotFound.With($"No workflow '{slug.Value}'");
    }

    /// <summary>Loads active workflow revisions for <paramref name="slugs"/> in one list query plus one revision query per distinct matching workflow; propagates store errors.</summary>
    internal async ValueTask<Result<Dictionary<string, ActiveWorkflowInfo>>> LoadActiveWorkflows(IReadOnlyCollection<WorkflowSlug> slugs, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, ActiveWorkflowInfo>(StringComparer.Ordinal);
        if (slugs.Count == 0)
        {
            return result;
        }

        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var bySlug = listed.Value.ToDictionary(static w => w.Slug.Value, StringComparer.Ordinal);
        foreach (var slug in slugs.Select(static s => s.Value).Distinct(StringComparer.Ordinal))
        {
            var resolved = await LoadOneActive(bySlug.GetValueOrDefault(slug), cancellationToken).ConfigureAwait(false);
            if (resolved.IsError)
            {
                return resolved.Error;
            }

            result[slug] = resolved.Value;
        }

        return result;
    }

    private async ValueTask<Result<ActiveWorkflowInfo>> LoadOneActive(WorkflowRecord? wf, CancellationToken cancellationToken)
    {
        if (wf is null || wf.ActiveRevision is not { } active)
        {
            return new ActiveWorkflowInfo(wf, Revision: null, SpecHash: null);
        }

        var rev = await workflows.GetRevision(wf.Id, active, cancellationToken).ConfigureAwait(false);
        return rev.IsError
            ? rev.Error
            : new ActiveWorkflowInfo(wf, rev.Value, GraphJson.Hash(rev.Value.Spec));
    }

    internal sealed record ActiveWorkflowInfo(WorkflowRecord? Record, WorkflowRevision? Revision, string? SpecHash);
}

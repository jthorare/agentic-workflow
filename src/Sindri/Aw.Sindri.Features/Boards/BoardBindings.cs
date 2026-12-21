using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Manages column-to-workflow bindings, board `auto_move` settings, and dry-run previews (issue 5248).
/// Every write is durable in the ledger and projected into `view_board_bindings` / `view_boards`, so restarts preserve bindings.
/// </summary>
internal sealed partial class BoardBindings(
    IViewReader views,
    ILedgerStore ledger,
    HeldLease held,
    EventFactory events,
    IProjectorStatus progress,
    IWorkflowStore workflows,
    TimeProvider clock) : IBoardBindingSync
{
    internal IViewReader Views { get; } = views;

    internal ILedgerStore Ledger { get; } = ledger;

    internal HeldLease Held { get; } = held;

    internal EventFactory Events { get; } = events;

    /// <summary>Lists all bindings configured on <paramref name="board"/>.</summary>
    internal async ValueTask<Result<IReadOnlyList<BoardBindingRow>>> List(BoardId board, CancellationToken cancellationToken)
    {
        var ready = await ViewsReady.Wait(progress, Ledger, "board bindings weren't read", cancellationToken).ConfigureAwait(false);
        return ready.IsError ? ready.Error : await Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, board.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates or updates a column-to-workflow binding, pinning the workflow's active revision, canonical spec hash and board repo.</summary>
    internal async ValueTask<Result<BoardBindingResponse>> Save(SaveBoardBindingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Held.Current is not { } grant)
        {
            return NotRunning();
        }

        var resolved = await ResolveForSave(request, cancellationToken).ConfigureAwait(false);
        return resolved.IsError
            ? resolved.Error
            : await WriteSaved(request, resolved.Value, grant, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Pauses, resumes or disables an existing binding; disabling preserves all cards, decisions and history.</summary>
    internal async ValueTask<Result<BoardBindingResponse>> SetState(SetBoardBindingStateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Held.Current is not { } grant)
        {
            return NotRunning();
        }

        var ready = await ViewsReady.Wait(progress, Ledger, "board binding wasn't changed", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var existing = await Views.Get<BoardBindingRow>(ViewNames.BoardBindings, request.BindingId, cancellationToken).ConfigureAwait(false);
        if (existing.IsError)
        {
            return existing.Error;
        }

        if (existing.Value is not { } current || !string.Equals(current.Board.Value, request.Board, StringComparison.Ordinal))
        {
            return SindriErrors.BoardBindingNotFound.With($"No binding '{request.BindingId}' on board '{request.Board}'");
        }

        var nextRev = current.Revision + 1;
        var payload = new BoardBindingStateSet(current.Id, current.Board, request.Paused, request.Disabled, nextRev);
        var entry = Events.Entry(EventTypes.BoardBindingStateSet, payload, RevisionKey(current.Id, nextRev));
        var appended = await Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        return appended.Value.AlreadyRecorded
            ? Conflict(current.Id, nextRev)
            : new BoardBindingResponse(current with { Paused = request.Paused, Disabled = request.Disabled, Revision = nextRev, UpdatedAt = entry.Envelope.OccurredAt }, appended.Value.Sequence);
    }

    /// <summary>Updates a board's `auto_move` setting.</summary>
    internal async ValueTask<Result<BoardSettingsResponse>> SetAutoMove(SetBoardSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Held.Current is not { } grant)
        {
            return NotRunning();
        }

        var board = await LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var payload = new BoardSettingsUpdated(board.Value.Id, request.AutoMove);
        var entry = Events.Entry(EventTypes.BoardSettingsUpdated, payload, string.Create(CultureInfo.InvariantCulture, $"board.settings.updated:{board.Value.Id.Value}:{request.AutoMove}:{clock.GetUtcNow().UtcTicks}"));
        var appended = await Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : new BoardSettingsResponse(board.Value with { AutoMove = request.AutoMove }, appended.Value.Sequence);
    }

    /// <summary>Dry-run preview of a binding against a sample or stored card without writing anything to the ledger.</summary>
    internal async ValueTask<Result<PreviewBoardBindingResponse>> Preview(PreviewBoardBindingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resolved = await ResolveForSave(request.Binding, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return new PreviewBoardBindingResponse(WouldDispatch: false, resolved.Error.Code, resolved.Error.Message, PinnedRevision: null, PinnedSpecHash: null, PinnedRepo: null, MappedInputs: null);
        }

        var r = resolved.Value;
        var previewId = ParseOrDeriveId(request.Binding, r);
        var actionName = NormalizedAction(r.Event, request.Binding.ActionName);
        var candidate = new BoardBindingRow(
            previewId, r.Board.Id, r.Column, r.Event, actionName, request.Binding.Filter, r.Slug, r.ActiveRevision, r.SpecHash, r.Board.Repo,
            request.Binding.InputMap, r.OutcomeDestination, Paused: false, Disabled: false, Revision: 1, clock.GetUtcNow());
        var transition = new BoardBindingTransition(request.SampleCard.Id, request.SampleCard.Version, r.Event, request.FromColumn, request.ToColumn ?? request.SampleCard.Column, request.ActionName ?? actionName);
        var decision = BoardBindingRules.Evaluate(candidate, request.SampleCard, r.Board, transition, new BoardBindingWorkflowState(r.ActiveRevision, r.SpecHash));
        return new PreviewBoardBindingResponse(decision.ShouldDispatch, decision.Code, decision.Reason, r.ActiveRevision, r.SpecHash, r.Board.Repo, decision.MappedInputs);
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

    internal static Error NotRunning() => SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");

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

    private async ValueTask<Result<BoardBindingResponse>> WriteSaved(SaveBoardBindingRequest request, ResolvedBinding r, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var id = ParseOrDeriveId(request, r);
        var existing = await Views.Get<BoardBindingRow>(ViewNames.BoardBindings, id.Value, cancellationToken).ConfigureAwait(false);
        if (existing.IsError)
        {
            return existing.Error;
        }

        var nextRev = (existing.Value?.Revision ?? 0) + 1;
        var saved = new BoardBindingSaved(
            id, r.Board.Id, r.Column, r.Event, NormalizedAction(r.Event, request.ActionName),
            request.Filter, r.Slug, r.ActiveRevision, r.SpecHash, r.Board.Repo, request.InputMap, r.OutcomeDestination, nextRev);
        var entry = Events.Entry(EventTypes.BoardBindingSaved, saved, RevisionKey(id, nextRev));
        var appended = await Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        if (appended.Value.AlreadyRecorded)
        {
            return Conflict(id, nextRev);
        }

        var row = new BoardBindingRow(
            saved.Id, saved.Board, saved.Column, saved.Event, saved.ActionName, saved.Filter, saved.Workflow, saved.WorkflowRevision,
            saved.SpecHash, saved.Repo, saved.InputMap, saved.OutcomeDestination,
            Paused: existing.Value?.Paused ?? false, Disabled: existing.Value?.Disabled ?? false, Revision: nextRev, UpdatedAt: entry.Envelope.OccurredAt);
        return new BoardBindingResponse(row, appended.Value.Sequence);
    }

    private async ValueTask<Result<ResolvedBinding>> ResolveForSave(SaveBoardBindingRequest request, CancellationToken cancellationToken)
    {
        if (!WorkflowSlug.TryFrom(request.Workflow, out var slug))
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

        var validated = BoardBindingRules.Validate(board.Value, new BoardBindingDraft(request.Column, request.Event, request.ActionName, request.OutcomeDestination, pinned.Value.SpecHash));
        return validated.IsError
            ? validated.Error
            : new ResolvedBinding(board.Value, slug, pinned.Value.Revision, pinned.Value.SpecHash, validated.Value.Column, validated.Value.Event, validated.Value.OutcomeDestination);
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

    private async ValueTask<Result<BoardRow>> LoadBoard(string boardText, CancellationToken cancellationToken)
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

    private static Error Conflict(BoardBindingId id, long revision) =>
        SindriErrors.CardConflict.With(string.Create(CultureInfo.InvariantCulture, $"Binding '{id.Value}' changed concurrently at revision {revision}; retry"));

    private static string RevisionKey(BoardBindingId id, long revision) => string.Create(CultureInfo.InvariantCulture, $"board.binding:{id.Value}:r{revision}");
    private static BoardBindingId ParseOrDeriveId(SaveBoardBindingRequest request, ResolvedBinding r) =>
        !string.IsNullOrWhiteSpace(request.Id) && BoardBindingId.TryFrom(request.Id.Trim(), out var parsed)
            ? parsed : BoardBindingRules.IdFor(r.Board.Id, r.Column, r.Event, r.Slug.Value, request.ActionName);
    private static string? NormalizedAction(string eventKind, string? actionName) => string.Equals(eventKind, BoardBindingRules.EventAction, StringComparison.Ordinal) ? actionName?.Trim() : null;
    private sealed record ResolvedBinding(BoardRow Board, WorkflowSlug Slug, int ActiveRevision, string SpecHash, string Column, string Event, string? OutcomeDestination);
    internal sealed record ActiveWorkflowInfo(WorkflowRecord? Record, WorkflowRevision? Revision, string? SpecHash);
}

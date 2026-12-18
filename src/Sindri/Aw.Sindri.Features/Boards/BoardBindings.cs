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
internal sealed class BoardBindings(
    IViewReader views,
    ILedgerStore ledger,
    HeldLease held,
    EventFactory events,
    IProjectorStatus progress,
    IWorkflowStore workflows,
    TimeProvider clock)
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(5);

    internal IViewReader Views { get; } = views;

    internal ILedgerStore Ledger { get; } = ledger;

    internal HeldLease Held { get; } = held;

    internal EventFactory Events { get; } = events;

    /// <summary>Lists all bindings configured on <paramref name="board"/>.</summary>
    internal async ValueTask<Result<IReadOnlyList<BoardBindingRow>>> List(BoardId board, CancellationToken cancellationToken)
    {
        var ready = await WaitViews(cancellationToken).ConfigureAwait(false);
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
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        return await WriteSaved(request, resolved.Value, grant, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Pauses, resumes or disables an existing binding; disabling preserves all cards, decisions and history.</summary>
    internal async ValueTask<Result<BoardBindingResponse>> SetState(SetBoardBindingStateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Held.Current is not { } grant)
        {
            return NotRunning();
        }

        var ready = await WaitViews(cancellationToken).ConfigureAwait(false);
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
        var entry = Events.Entry(EventTypes.BoardBindingStateSet, payload, string.Create(CultureInfo.InvariantCulture, $"board.binding.state:{current.Id.Value}:r{nextRev}"));
        var appended = await Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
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
        var wf = await FindWorkflow(r.Slug, cancellationToken).ConfigureAwait(false);
        var transition = new BoardBindingTransition(request.SampleCard.Id, request.SampleCard.Version, r.Event, request.FromColumn, request.ToColumn ?? request.SampleCard.Column, request.ActionName ?? actionName);
        var decision = BoardBindingRules.Evaluate(candidate, request.SampleCard, r.Board, transition, new BoardBindingWorkflowState(wf.IsSuccess ? wf.Value.ActiveRevision : null, r.SpecHash));
        return new PreviewBoardBindingResponse(decision.ShouldDispatch, decision.Code, decision.Reason, r.ActiveRevision, r.SpecHash, r.Board.Repo, decision.MappedInputs);
    }

    internal async ValueTask<(WorkflowRecord? Record, WorkflowRevision? Revision, string? SpecHash)> ActiveRevision(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        var found = await FindWorkflow(slug, cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value.ActiveRevision is not { } active)
        {
            return (found.IsSuccess ? found.Value : null, null, null);
        }

        var rev = await workflows.GetRevision(found.Value.Id, active, cancellationToken).ConfigureAwait(false);
        return rev.IsError ? (found.Value, null, null) : (found.Value, rev.Value, GraphJson.Hash(rev.Value.Spec));
    }

    internal static Error NotRunning() => SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");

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
        var entry = Events.Entry(EventTypes.BoardBindingSaved, saved, string.Create(CultureInfo.InvariantCulture, $"board.binding.saved:{id.Value}:r{nextRev}"));
        var appended = await Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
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

        var ready = await WaitViews(cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var board = await Views.Get<BoardRow>(ViewNames.Boards, boardId.Value, cancellationToken).ConfigureAwait(false);
        return board.IsError ? board.Error : board.Value ?? (Result<BoardRow>)SindriErrors.BoardNotFound.With($"No board {boardId.Value}");
    }

    private async ValueTask<Result<WorkflowRecord>> FindWorkflow(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var found = listed.Value.FirstOrDefault(w => string.Equals(w.Slug.Value, slug.Value, StringComparison.Ordinal));
        return found is null ? SindriErrors.GraphNotFound.With($"No workflow '{slug.Value}'") : found;
    }

    private async ValueTask<Result<Unit>> WaitViews(CancellationToken cancellationToken)
    {
        var head = await Ledger.Head(cancellationToken).ConfigureAwait(false);
        return head.IsError ? head.Error : await progress.WaitFor(head.Value, _wait, cancellationToken).ConfigureAwait(false);
    }

    private static BoardBindingId ParseOrDeriveId(SaveBoardBindingRequest request, ResolvedBinding r) =>
        !string.IsNullOrWhiteSpace(request.Id) && BoardBindingId.TryFrom(request.Id.Trim(), out var parsed)
            ? parsed
            : BoardBindingRules.IdFor(r.Board.Id, r.Column, r.Event, r.Slug.Value, request.ActionName);

    private static string? NormalizedAction(string eventKind, string? actionName) =>
        string.Equals(eventKind, BoardBindingRules.EventAction, StringComparison.Ordinal) ? actionName?.Trim() : null;

    private sealed record ResolvedBinding(BoardRow Board, WorkflowSlug Slug, int ActiveRevision, string SpecHash, string Column, string Event, string? OutcomeDestination);
}

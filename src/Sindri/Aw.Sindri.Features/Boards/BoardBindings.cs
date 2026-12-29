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
    private const int MaxSkills = 20;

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

        if (await ClosedBySwitchingOn(request, current, cancellationToken).ConfigureAwait(false) is { } circle)
        {
            return circle;
        }

        return await WriteState(request, current, grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardBindingResponse>> WriteState(SetBoardBindingStateRequest request, BoardBindingRow current, LeaseGrant grant, CancellationToken cancellationToken)
    {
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
        if (await ClosedCircle(previewId, r.Board.Id, r.Draft, cancellationToken).ConfigureAwait(false) is { } circle)
        {
            return new PreviewBoardBindingResponse(WouldDispatch: false, circle.Code, circle.Message, PinnedRevision: null, PinnedSpecHash: null, PinnedRepo: null, MappedInputs: null);
        }

        var actionName = NormalizedAction(r.Event, request.Binding.ActionName);
        var candidate = new BoardBindingRow(
            previewId, r.Board.Id, r.Column, r.Event, actionName, request.Binding.Filter, r.Slug, r.ActiveRevision, r.SpecHash, r.Board.Repo,
            request.Binding.InputMap, r.OutcomeDestination, Paused: false, Disabled: false, Revision: 1, clock.GetUtcNow())
        {
            Skills = r.Skills,
            MaxAutoEntries = r.MaxAutoEntries,
        };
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

        if (await ClosedBySaving(existing.Value, id, r, cancellationToken).ConfigureAwait(false) is { } circle)
        {
            return circle;
        }

        if (Clash(existing.Value, id, r) is { } clash)
        {
            return clash;
        }

        var nextRev = (existing.Value?.Revision ?? 0) + 1;
        var saved = Saved(request, r, id, nextRev);
        var entry = Events.Entry(SavedType(saved), saved, RevisionKey(id, nextRev));
        var appended = await Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        if (appended.Value.AlreadyRecorded)
        {
            return Conflict(id, nextRev);
        }

        return new BoardBindingResponse(Row(saved, existing.Value, entry.Envelope.OccurredAt), appended.Value.Sequence);
    }

    private static BoardBindingSaved Saved(SaveBoardBindingRequest request, ResolvedBinding r, BoardBindingId id, long nextRev) => new(
        id, r.Board.Id, r.Column, r.Event, NormalizedAction(r.Event, request.ActionName),
        r.Filter ?? request.Filter, r.Slug, r.ActiveRevision, r.SpecHash, r.Board.Repo, request.InputMap, r.OutcomeDestination, nextRev)
    {
        Skills = r.Skills,
        MaxAutoEntries = r.MaxAutoEntries,
        Guidance = r.Guidance,
        Workflows = r.Workflows,
    };

    private static Error? Clash(BoardBindingRow? existing, BoardBindingId id, ResolvedBinding r)
    {
        // why: an older build reads only one of the two kinds, so a rule never turns into the other
        if (existing is not null && (existing.Skills is null) != (r.Skills is null))
        {
            return SindriErrors.InvalidInput.With($"the rule {id.Value} holds a column's skills; nothing was saved (fix: leave the id out, or remove that rule first)");
        }

        // why: the rule's other parts were read before, so a change since then must not be written over
        return r.Read is { } read && read != (existing?.Revision ?? 0) ? Conflict(id, read + 1) : null;
    }

    private static BoardBindingRow Row(BoardBindingSaved saved, BoardBindingRow? before, DateTimeOffset at) => new(
        saved.Id, saved.Board, saved.Column, saved.Event, saved.ActionName, saved.Filter, saved.Workflow, saved.WorkflowRevision,
        saved.SpecHash, saved.Repo, saved.InputMap, saved.OutcomeDestination,
        Paused: before?.Paused ?? false, Disabled: before?.Disabled ?? false, Revision: saved.Revision, UpdatedAt: at)
    {
        Skills = saved.Skills,
        MaxAutoEntries = saved.MaxAutoEntries,
        Guidance = saved.Guidance,
        Workflows = saved.Workflows,
    };

    private static string SavedType(BoardBindingSaved saved) => saved.Skills is null ? EventTypes.BoardBindingSaved : EventTypes.BoardColumnRuleSaved;

    private static Error Conflict(BoardBindingId id, long revision) =>
        SindriErrors.CardConflict.With(string.Create(CultureInfo.InvariantCulture, $"Binding '{id.Value}' changed concurrently at revision {revision}; retry"));

    private static string RevisionKey(BoardBindingId id, long revision) => string.Create(CultureInfo.InvariantCulture, $"board.binding:{id.Value}:r{revision}");
    private static BoardBindingId ParseOrDeriveId(SaveBoardBindingRequest request, ResolvedBinding r) =>
        !string.IsNullOrWhiteSpace(request.Id) && BoardBindingId.TryFrom(request.Id.Trim(), out var parsed)
            ? parsed : BoardBindingRules.IdFor(r.Board.Id, r.Column, r.Event, r.Slug?.Value ?? string.Empty, request.ActionName);
    private static string? NormalizedAction(string eventKind, string? actionName) => string.Equals(eventKind, BoardBindingRules.EventAction, StringComparison.Ordinal) ? actionName?.Trim() : null;
    private sealed record ResolvedBinding(BoardRow Board, WorkflowSlug? Slug, int ActiveRevision, string? SpecHash, string Column, string Event, string? OutcomeDestination, IReadOnlyList<BoardColumnSkill>? Skills, int? MaxAutoEntries)
    {
        public string? Guidance { get; init; }
        public IReadOnlyList<WorkflowSlug>? Workflows { get; init; }
        public BoardBindingFilter? Filter { get; init; }
        public long? Read { get; init; }

        internal BoardBindingDraft Draft => new(Column, Event, ActionName: null, OutcomeDestination, SpecHash) { MaxAutoEntries = MaxAutoEntries };
    }

    internal sealed record ActiveWorkflowInfo(WorkflowRecord? Record, WorkflowRevision? Revision, string? SpecHash);
}

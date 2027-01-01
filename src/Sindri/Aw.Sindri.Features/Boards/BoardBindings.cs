using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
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
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class BoardBindings(
    IBoardViewReader views,
    IBoardLedger ledger,
    HeldLease held,
    EventFactory events,
    IProjectorStatus progress,
    IWorkflowStore workflows,
    TimeProvider clock) : IBoardBindingSync
{
    private const int MaxSkills = 20;

    internal IBoardViewReader Views { get; } = views;

    internal IBoardLedger Ledger { get; } = ledger;

    internal HeldLease Held { get; } = held;

    internal EventFactory Events { get; } = events;

    internal ValueTask<Result<Unit>> Ready(string notDone, CancellationToken cancellationToken) =>
        ViewsReady.Wait(progress, Ledger, notDone, cancellationToken);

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

    /// <summary>Updates a board's `auto_move` setting and its own agent limit.</summary>
    internal async ValueTask<Result<BoardSettingsResponse>> SetAutoMove(SetBoardSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request is { AutoMove: null, MaxConcurrentAgents: null, AutoMergeProven: null, ClosePolicy: null, ProofRunner: null }
            or { MaxConcurrentAgents: < 0 })
        {
            return SindriErrors.InvalidInput.With(
                "a board's settings take autoMove (true or false), maxConcurrentAgents " +
                "(0 for no limit, or a whole number above 0), or proof settings; nothing was changed");
        }

        if (Held.Current is not { } grant)
        {
            return NotRunning();
        }

        var board = await LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        if (request.ProofRunner is { } runner && !runner.IsValid())
        {
            return SindriErrors.InvalidInput.With("proofRunner needs an argument list, valid environment names and a timeout of 10 to 900 seconds");
        }

        var payload = new BoardSettingsUpdated(board.Value.Id, request.AutoMove ?? board.Value.AutoMove,
            request.AutoMergeProven, request.ClosePolicy, request.ProofRunner)
        { MaxConcurrentAgents = request.MaxConcurrentAgents };
        var entry = Events.Entry(EventTypes.BoardSettingsUpdated, payload, string.Create(CultureInfo.InvariantCulture, $"board.settings.updated:{board.Value.Id.Value}:{payload.AutoMove}:{payload.MaxConcurrentAgents}:{clock.GetUtcNow().UtcTicks}"));
        var appended = await Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : new BoardSettingsResponse(board.Value.Apply(payload), appended.Value.Sequence);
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
        var existing = await Views.Get<BoardBindingRow>(ViewNames.BoardBindings, previewId.Value, cancellationToken).ConfigureAwait(false);
        if (existing.IsError)
        {
            return existing.Error;
        }

        r = r.Over(existing.Value);
        if (await ClosedCircle(previewId, r.Board.Id, r.Draft, r.Destinations, cancellationToken).ConfigureAwait(false) is { } circle)
        {
            return new PreviewBoardBindingResponse(WouldDispatch: false, circle.Code, circle.Message, PinnedRevision: null, PinnedSpecHash: null, PinnedRepo: null, MappedInputs: null);
        }

        var actionName = NormalizedAction(r.Event, request.Binding.ActionName);
        var candidate = new BoardBindingRow(
            previewId, r.Board.Id, r.Column, r.Event, actionName, r.Filter ?? request.Binding.Filter, r.Slug, r.ActiveRevision, r.SpecHash, r.Board.Repo,
            request.Binding.InputMap, r.OutcomeDestination, Paused: false, Disabled: false, Revision: 1, clock.GetUtcNow())
        {
            Skills = r.Skills,
            OutcomeRoutes = r.OutcomeRoutes,
            MaxAutoEntries = r.MaxAutoEntries,
            Guidance = r.Guidance,
            Workflows = r.Workflows,
            MemoryNames = r.MemoryNames,
            MemoryLimit = r.MemoryLimit,
        };
        var transition = new BoardBindingTransition(request.SampleCard.Id, request.SampleCard.Version, r.Event, request.FromColumn, request.ToColumn ?? request.SampleCard.Column, request.ActionName ?? actionName);
        var decision = BoardBindingRules.Evaluate(candidate, request.SampleCard, r.Board, transition, new BoardBindingWorkflowState(r.ActiveRevision, r.SpecHash));
        return new PreviewBoardBindingResponse(decision.ShouldDispatch, decision.Code, decision.Reason, r.ActiveRevision, r.SpecHash, r.Board.Repo, decision.MappedInputs);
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

        r = r.Over(existing.Value);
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

        return appended.Value.AlreadyRecorded
            ? Conflict(id, nextRev)
            : new BoardBindingResponse(Row(saved, existing.Value, entry.Envelope.OccurredAt), appended.Value.Sequence);
    }

    private static BoardBindingSaved Saved(SaveBoardBindingRequest request, ResolvedBinding r, BoardBindingId id, long nextRev) => new(
        id, r.Board.Id, r.Column, r.Event, NormalizedAction(r.Event, request.ActionName),
        r.Filter ?? request.Filter, r.Slug, r.ActiveRevision, r.SpecHash, r.Board.Repo, request.InputMap, r.OutcomeDestination, nextRev)
    {
        Skills = r.Skills,
        OutcomeRoutes = r.OutcomeRoutes,
        MaxAutoEntries = r.MaxAutoEntries,
        Guidance = r.Guidance,
        Workflows = r.Workflows,
        MemoryNames = r.MemoryNames,
        MemoryLimit = r.MemoryLimit,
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
        OutcomeRoutes = saved.OutcomeRoutes,
        MaxAutoEntries = saved.MaxAutoEntries,
        Guidance = saved.Guidance,
        Workflows = saved.Workflows,
        MemoryNames = saved.MemoryNames,
        MemoryLimit = saved.MemoryLimit,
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
        internal IReadOnlyDictionary<string, string>? OutcomeRoutes { get; init; }
        public string? Guidance { get; init; }
        public IReadOnlyList<WorkflowSlug>? Workflows { get; init; }
        public IReadOnlyList<string>? MemoryNames { get; init; }
        public int? MemoryLimit { get; init; }
        public BoardBindingFilter? Filter { get; init; }
        public long? Read { get; init; }

        internal BoardBindingDraft Draft => new(Column, Event, ActionName: null, OutcomeDestination, SpecHash) { MaxAutoEntries = MaxAutoEntries };

        // why: a caller that doesn't know the routes, such as an older one, must not take them away; an empty map or dropping skills does
        internal ResolvedBinding Over(BoardBindingRow? before) =>
            this with { OutcomeRoutes = Skills is { Count: > 0 } && (OutcomeRoutes ?? InUse(before)?.OutcomeRoutes) is { Count: > 0 } routes ? routes : null };

        internal IReadOnlyList<string> Destinations => ColumnOutcomes.Destinations(OutcomeDestination, OutcomeRoutes);
    }
}

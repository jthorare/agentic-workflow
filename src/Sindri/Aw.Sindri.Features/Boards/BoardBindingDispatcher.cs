using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Guarded transition dispatch, durable dedupe, explicit retry, and AutoMove outcome handling for board bindings (issue 5248).</summary>
internal sealed class BoardBindingDispatcher(
    BoardBindings store,
    IGraphRunStarter starter,
    IBoardCards cards,
    ICardAutomationGate gate) : IBoardBindingDispatcher
{
    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<WorkflowRunId>>> DispatchTransition(BoardBindingTransition transition, CancellationToken cancellationToken = default)
    {
        var detailed = await DispatchDetailed(transition, cancellationToken).ConfigureAwait(false);
        if (detailed.IsError)
        {
            return detailed.Error;
        }

        List<WorkflowRunId> started = [];
        foreach (var entry in detailed.Value)
        {
            if (entry.Dispatched && entry.RunId is { Length: > 0 } runId)
            {
                started.Add(WorkflowRunId.From(runId));
            }
        }

        return Results.Success<IReadOnlyList<WorkflowRunId>>(started);
    }

    /// <summary>Dispatches matching bindings and returns per-binding diagnostic entries (dispatched, deduplicated, skipped, refused).</summary>
    internal async ValueTask<Result<IReadOnlyList<BoardBindingDispatchEntry>>> DispatchDetailed(BoardBindingTransition transition, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transition);
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        return await gate.Automated(transition.Card, async (freshCard, ct) =>
        {
            if (freshCard.Version != transition.ExpectedVersion)
            {
                return Results.Success<IReadOnlyList<BoardBindingDispatchEntry>>(
                    [new BoardBindingDispatchEntry("*", Dispatched: false, Deduplicated: false, Code: SindriErrors.CardConflict.Code, Reason: string.Create(CultureInfo.InvariantCulture, $"Card {freshCard.Id.Value} moved to version {freshCard.Version} before transition v{transition.ExpectedVersion} dispatched."))]);
            }

            return await DispatchUnderLock(freshCard, transition, grant, ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<Result<bool>> ApplyOutcome(BoardCardId card, BoardBindingId binding, bool succeeded, CancellationToken cancellationToken = default) =>
        !succeeded
            ? false
            : await gate.Automated(card, (freshCard, ct) => MoveOnOutcome(freshCard, binding, ct), cancellationToken).ConfigureAwait(false);

    private async ValueTask<Result<bool>> MoveOnOutcome(BoardCardRow freshCard, BoardBindingId binding, CancellationToken ct)
    {
        var dest = await OutcomeDestination(freshCard, binding, ct).ConfigureAwait(false);
        if (dest.IsError || dest.Value is null)
        {
            return dest.IsError ? dest.Error : false;
        }

        var moved = await cards.Move(new BoardCardMoving(freshCard.Id, dest.Value, freshCard.Version), ct).ConfigureAwait(false);
        if (moved.IsError)
        {
            return moved.Error;
        }

        if (moved.Value.Changed && store.Held.Current is { } grant)
        {
            var next = new BoardBindingTransition(moved.Value.Card.Id, moved.Value.Card.Version, BoardBindingRules.EventEnter, freshCard.Column, dest.Value, OriginBinding: binding);
            _ = await DispatchUnderLock(moved.Value.Card, next, grant, ct).ConfigureAwait(false);
        }

        return moved.Value.Changed;
    }

    private async ValueTask<Result<string?>> OutcomeDestination(BoardCardRow freshCard, BoardBindingId binding, CancellationToken ct)
    {
        var board = await store.Views.Get<BoardRow>(ViewNames.Boards, freshCard.Board.Value, ct).ConfigureAwait(false);
        if (board.IsError || board.Value is not { AutoMove: true })
        {
            return board.IsError ? board.Error : Results.Success<string?>(value: null);
        }

        var row = await store.Views.Get<BoardBindingRow>(ViewNames.BoardBindings, binding.Value, ct).ConfigureAwait(false);
        if (row.IsError || row.Value is not { Disabled: false, OutcomeDestination: { Length: > 0 } dest })
        {
            return row.IsError ? row.Error : Results.Success<string?>(value: null);
        }

        return string.Equals(freshCard.Column, dest, StringComparison.OrdinalIgnoreCase)
            ? Results.Success<string?>(value: null)
            : Results.Success<string?>(dest);
    }

    private async ValueTask<Result<IReadOnlyList<BoardBindingDispatchEntry>>> DispatchUnderLock(BoardCardRow freshCard, BoardBindingTransition transition, LeaseGrant grant, CancellationToken ct)
    {
        var board = await store.Views.Get<BoardRow>(ViewNames.Boards, freshCard.Board.Value, ct).ConfigureAwait(false);
        if (board.IsError || board.Value is null)
        {
            return board.IsError ? board.Error : SindriErrors.BoardNotFound.With($"No board {freshCard.Board.Value}");
        }

        var bindings = await store.Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, freshCard.Board.Value, ct).ConfigureAwait(false);
        if (bindings.IsError)
        {
            return bindings.Error;
        }

        var context = new DispatchContext(freshCard, board.Value, transition, grant);
        var entries = new List<BoardBindingDispatchEntry>();
        foreach (var binding in bindings.Value.OrderBy(static b => b.Id.Value, StringComparer.Ordinal))
        {
            var entry = await TryDispatchOne(binding, context, ct).ConfigureAwait(false);
            if (entry.IsError)
            {
                return entry.Error;
            }

            if (entry.Value is not null)
            {
                entries.Add(entry.Value);
            }
        }

        return Results.Success<IReadOnlyList<BoardBindingDispatchEntry>>(entries);
    }

    private async ValueTask<Result<BoardBindingDispatchEntry?>> TryDispatchOne(BoardBindingRow binding, DispatchContext context, CancellationToken ct)
    {
        var (wf, rev, activeHash) = await store.ActiveRevision(binding.Workflow, ct).ConfigureAwait(false);
        var decision = BoardBindingRules.Evaluate(binding, context.Card, context.Board, context.Transition, new BoardBindingWorkflowState(wf?.ActiveRevision, activeHash));
        if (!decision.ShouldDispatch || decision.DedupeKey is not { } dedupeKey || decision.MappedInputs is not { } mapped || wf is null || rev is null)
        {
            return SkipEntry(binding, decision);
        }

        return await StartAndLink(binding, context, new DispatchTarget(wf, rev, dedupeKey, mapped), ct).ConfigureAwait(false);
    }

    private static BoardBindingDispatchEntry? SkipEntry(BoardBindingRow binding, BoardBindingDecision decision) =>
        string.Equals(decision.Code, "transition_mismatch", StringComparison.Ordinal)
            ? null
            : new BoardBindingDispatchEntry(binding.Id.Value, Dispatched: false, Deduplicated: false, decision.Code, decision.Reason);

    private async ValueTask<Result<BoardBindingDispatchEntry?>> StartAndLink(BoardBindingRow binding, DispatchContext context, DispatchTarget target, CancellationToken ct)
    {
        var record = new BoardBindingDispatched(binding.Id, binding.Revision, context.Board.Id, context.Card.Id, context.Card.Version, context.Transition.Event, binding.Column, binding.Workflow, binding.WorkflowRevision, binding.SpecHash, target.DedupeKey);
        var appended = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingDispatched, record, target.DedupeKey), context.Grant, ct).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        if (appended.Value.AlreadyRecorded)
        {
            return new BoardBindingDispatchEntry(binding.Id.Value, Dispatched: false, Deduplicated: true, Code: "deduplicated", Reason: $"Already dispatched for {target.DedupeKey}");
        }

        var triggerJson = BuildTriggerJson(binding, context.Card, context.Transition.Event, target.Mapped);
        var started = await starter.Start(new GraphStartRequest(target.Workflow.Id, target.Workflow.Slug, binding.WorkflowRevision, OccurrenceOf(target.DedupeKey), triggerJson, ParseConcurrency(target.Revision.Spec.Concurrency)), ct).ConfigureAwait(false);
        if (started.IsError)
        {
            return started.Error;
        }

        _ = await cards.Link(new BoardCardLinking(context.Card.Id, BoardCardLinkKind.Run, started.Value.RunId.Value, From: $"binding:{binding.Id.Value}"), ct).ConfigureAwait(false);
        return new BoardBindingDispatchEntry(binding.Id.Value, Dispatched: true, Deduplicated: false, RunId: started.Value.RunId.Value);
    }

    private static int OccurrenceOf(string dedupeKey)
    {
        Span<byte> hash = stackalloc byte[32];
        _ = SHA256.HashData(Encoding.UTF8.GetBytes(dedupeKey), hash);
        var raw = BinaryPrimitives.ReadInt32BigEndian(hash) & 0x7FFFFFFF;
        return raw == 0 ? 1 : raw;
    }

    private static string BuildTriggerJson(BoardBindingRow binding, BoardCardRow card, string transitionEvent, IReadOnlyDictionary<string, string> inputs)
    {
        var payload = new JsonObject();
        foreach (var (key, value) in inputs)
        {
            payload[key] = value;
        }

        var trigger = new JsonObject
        {
            ["kind"] = "board_binding",
            ["bindingId"] = binding.Id.Value,
            ["bindingRevision"] = binding.Revision,
            ["event"] = transitionEvent,
            ["column"] = binding.Column,
            ["cardId"] = card.Id.Value,
            ["payload"] = payload,
        };
        return trigger.ToJsonString();
    }

    private static GraphConcurrency ParseConcurrency(string? mode) => mode switch
    {
        "queue" => GraphConcurrency.Queue,
        "unlimited" => GraphConcurrency.Unlimited,
        _ => GraphConcurrency.OnePerWorkflow,
    };

    private sealed record DispatchContext(BoardCardRow Card, BoardRow Board, BoardBindingTransition Transition, LeaseGrant Grant);

    private sealed record DispatchTarget(Core.Graph.WorkflowRecord Workflow, Core.Graph.WorkflowRevision Revision, string DedupeKey, IReadOnlyDictionary<string, string> Mapped);
}

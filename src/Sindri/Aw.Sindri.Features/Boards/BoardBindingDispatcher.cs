using System.Globalization;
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

/// <summary>
/// Guarded transition dispatch, durable dedupe and explicit retry for board bindings (issue 5248). What happens to the card when the run ends is <see cref="BoardRunOutcomes"/>.
/// Evaluates bindings inside <see cref="ICardAutomationGate.Automated"/> and releases the non-reentrant per-card lock before invoking
/// <see cref="IGraphRunStarter.Start"/> (which acquires the same gate via <c language="text">GraphRunStarter.WithCard</c>).
/// </summary>
internal sealed partial class BoardBindingDispatcher(
    BoardBindings store,
    IGraphRunStarter starter,
    IBoardCards cards,
    ICardAutomationGate gate,
    IColumnSkills columns,
    ICardColumnEntry columnEntries,
    ICardRuns? cardRuns = null) : IBoardBindingDispatcher
{
    private readonly ICardRuns? _cardRuns = cardRuns;

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<WorkflowRunId>>> DispatchTransition(BoardBindingTransition transition, CancellationToken cancellationToken = default)
    {
        var detailed = await DispatchDetailed(transition, cancellationToken).ConfigureAwait(false);
        return detailed.IsError
            ? detailed.Error
            : Results.Success<IReadOnlyList<WorkflowRunId>>([.. detailed.Value.Where(static e => e.Dispatched).Select(static e => e.RunId).OfType<string>().Where(static id => id.Length > 0).Select(WorkflowRunId.From)]);
    }

    /// <summary>Dispatches matching bindings and returns per-binding diagnostic entries (dispatched, deduplicated, skipped, refused).</summary>
    internal async ValueTask<Result<IReadOnlyList<BoardBindingDispatchEntry>>> DispatchDetailed(BoardBindingTransition transition, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transition);
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        // Phase 1 (under per-card lock): verify version, hands-off, bindings, pinned revision, and ledger dedupe.
        var planned = await gate.Automated(transition.Card, (freshCard, ct) => PlanUnderLock(freshCard, transition, ct), cancellationToken).ConfigureAwait(false);
        if (planned.IsError)
        {
            return string.Equals(planned.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal)
                ? Results.Success<IReadOnlyList<BoardBindingDispatchEntry>>([new BoardBindingDispatchEntry("*", Dispatched: false, Deduplicated: false, Code: SindriErrors.CardHandsOff.Code, Reason: planned.Error.Message)])
                : planned.Error;
        }

        // Phase 2 (outside per-card lock): call starter.Start so GraphRunStarter.WithCard never self-deadlocks,
        // then record BoardBindingDispatched only after Start succeeds so transient outages never poison dedupe.
        return await ExecutePlans(planned.Value, grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<DispatchBatch>> PlanUnderLock(BoardCardRow freshCard, BoardBindingTransition transition, CancellationToken ct)
    {
        if (freshCard.Version != transition.ExpectedVersion)
        {
            return new DispatchBatch(
                [new BoardBindingDispatchEntry("*", Dispatched: false, Deduplicated: false, Code: SindriErrors.CardConflict.Code, Reason: string.Create(CultureInfo.InvariantCulture, $"Card {freshCard.Id.Value} moved to version {freshCard.Version} before transition v{transition.ExpectedVersion} dispatched."))],
                []);
        }

        var board = await store.Views.Get<BoardRow>(ViewNames.Boards, freshCard.Board.Value, ct).ConfigureAwait(false);
        if (board.IsError || board.Value is not { Archived: false })
        {
            return board.IsError ? board.Error : SindriErrors.BoardNotFound.With($"No board {freshCard.Board.Value}");
        }

        var bindings = await store.Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, freshCard.Board.Value, ct).ConfigureAwait(false);
        if (bindings.IsError)
        {
            return bindings.Error;
        }

        var batch = await EvaluateBindings(freshCard, board.Value, transition, Rules(transition, bindings.Value), ct).ConfigureAwait(false);
        return batch is { IsSuccess: true, Value.HasWork: true } && transition.RetryAttempt == 0 && !string.Equals(transition.Event, BoardBindingRules.EventAction, StringComparison.OrdinalIgnoreCase)
            ? await StopChain(freshCard, BoardAutoChain.MaxEntries(bindings.Value, freshCard.Column), board.Value.AutoMove, batch.Value, ct).ConfigureAwait(false)
            : batch;
    }

    private async ValueTask<Result<DispatchBatch>> EvaluateBindings(
        BoardCardRow card, BoardRow board, BoardBindingTransition transition, IReadOnlyList<BoardBindingRow> bindings, CancellationToken ct)
    {
        var ordered = bindings.OrderBy(static b => b.Id.Value, StringComparer.Ordinal).ToList();
        var activeNeeded = ordered.Where(b => NeedsWorkflowLookup(b, card, board, transition)).Select(static b => b.Workflow).OfType<WorkflowSlug>().ToList();
        var activeMap = await store.LoadActiveWorkflows(activeNeeded, ct).ConfigureAwait(false);
        if (activeMap.IsError)
        {
            return activeMap.Error;
        }

        List<BoardBindingDispatchEntry> entries = [];
        List<DispatchPlan> plans = [];
        var context = new PlanContext(card, board, transition, activeMap.Value);
        foreach (var binding in ordered.Where(b => RunsWorkflow(b, transition)))
        {
            var step = await PlanOne(binding, context, ct).ConfigureAwait(false);
            if (step.IsError)
            {
                return step.Error;
            }

            if (step.Value.Entry is { } entry)
            {
                entries.Add(entry);
            }

            if (step.Value.Plan is { } plan)
            {
                plans.Add(plan);
            }
        }

        var skills = await PlanSkills(ordered, context, entries, ct).ConfigureAwait(false);
        return skills.IsError ? skills.Error : new DispatchBatch(entries, plans) { Skills = skills.Value };
    }

    // why: a column's own rule that pins a workflow sends its skills when the run asks for them (BoardRunOutcomes), not beside it
    private static bool RunsWorkflow(BoardBindingRow binding, BoardBindingTransition transition) =>
        binding.Skills is null || (binding.Workflow is not null && !transition.SkillsOnly);

    private static bool NeedsWorkflowLookup(BoardBindingRow binding, BoardCardRow card, BoardRow board, BoardBindingTransition transition) =>
        binding.Workflow is not null && BoardBindingRules.Evaluate(binding, card, board, transition, new BoardBindingWorkflowState(binding.WorkflowRevision, binding.SpecHash)).ShouldDispatch;

    private async ValueTask<Result<(BoardBindingDispatchEntry? Entry, DispatchPlan? Plan)>> PlanOne(BoardBindingRow binding, PlanContext context, CancellationToken ct)
    {
        var active = context.ActiveMap.GetValueOrDefault(binding.Workflow?.Value ?? string.Empty);
        var decision = BoardBindingRules.Evaluate(binding, context.Card, context.Board, context.Transition, State(binding, context));
        if (ResolveCandidate(decision, active) is not { } candidate)
        {
            return (SkipEntry(binding, decision), null);
        }

        var existing = await store.Ledger.ByKey(candidate.DedupeKey, ct).ConfigureAwait(false);
        if (existing.IsError)
        {
            return existing.Error;
        }

        if (existing.Value is not null)
        {
            return (new BoardBindingDispatchEntry(binding.Id.Value, Dispatched: false, Deduplicated: true, Code: "deduplicated", Reason: $"Already dispatched for {candidate.DedupeKey}"), null);
        }

        var move = await LastMove(context.Card, ct).ConfigureAwait(false);
        if (move.IsError)
        {
            return move.Error;
        }

        var triggerJson = BuildTriggerJson(binding, context.Card, context.Transition.Event, candidate.MappedInputs, move.Value);
        return (null, new DispatchPlan(binding, context.Board.Id, context.Card.Id, context.Card.Version, context.Transition.Event, candidate.Record, candidate.Revision, candidate.DedupeKey, triggerJson));
    }

    private static DispatchCandidate? ResolveCandidate(BoardBindingDecision decision, BoardBindings.ActiveWorkflowInfo? active) =>
        decision is { ShouldDispatch: true, DedupeKey: { } key, MappedInputs: { } inputs } && active is { Record: { } wf, Revision: { } rev }
            ? new DispatchCandidate(key, inputs, wf, rev)
            : null;

    private async ValueTask<Result<IReadOnlyList<BoardBindingDispatchEntry>>> ExecutePlans(DispatchBatch batch, LeaseGrant grant, CancellationToken ct)
    {
        List<BoardBindingDispatchEntry> results = [.. batch.ImmediateEntries];
        foreach (var plan in batch.Plans)
        {
            var executed = await StartRecordAndLink(plan, grant, ct).ConfigureAwait(false);
            if (executed.IsError)
            {
                return executed.Error;
            }

            results.Add(executed.Value);
        }

        foreach (var plan in batch.Skills)
        {
            var sent = await Send(plan, grant, ct).ConfigureAwait(false);
            if (sent.IsError)
            {
                return sent.Error;
            }

            results.Add(sent.Value);
        }

        return Results.Success<IReadOnlyList<BoardBindingDispatchEntry>>(results);
    }

    private async ValueTask<Result<BoardBindingDispatchEntry>> StartRecordAndLink(DispatchPlan plan, LeaseGrant grant, CancellationToken ct)
    {
        var works = await OwnRunWorks(plan, ct).ConfigureAwait(false);
        if (works.IsError || works.Value)
        {
            return works.IsError ? works.Error : new BoardBindingDispatchEntry(plan.Binding.Id.Value, Dispatched: false, Deduplicated: true, Code: "running", Reason: $"The card's run for this column still works ({plan.DedupeKey})");
        }

        var request = new GraphStartRequest(
            plan.Workflow.Id, plan.Workflow.Slug, plan.Binding.WorkflowRevision,
            GraphOccurrence.Of(plan.DedupeKey), plan.TriggerJson, ConcurrencyOf(plan));
        var started = await starter.Start(request, ct).ConfigureAwait(false);
        if (started.IsError)
        {
            return string.Equals(started.Error.Code, SindriErrors.GraphRunIdTaken.Code, StringComparison.Ordinal)
                ? new BoardBindingDispatchEntry(plan.Binding.Id.Value, Dispatched: false, Deduplicated: true, Code: "deduplicated", Reason: $"Already dispatched for {plan.DedupeKey}")
                : started.Error;
        }

        if (started.Value.Kind == GraphStartKind.Skipped)
        {
            return await SayBusy(plan, grant, ct).ConfigureAwait(false);
        }

        var runId = started.Value.RunId;
        // why: only a rule with no workflow has no spec hash, and it starts no run
        var record = new BoardBindingDispatched(plan.Binding.Id, plan.Binding.Revision, plan.BoardId, plan.CardId, plan.CardVersion, plan.Event, plan.Binding.Column, plan.Workflow.Slug, plan.Binding.WorkflowRevision, plan.Binding.SpecHash!, plan.DedupeKey, runId);
        var appended = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingDispatched, record, plan.DedupeKey), grant, ct).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        var linked = await cards.Link(new BoardCardLinking(plan.CardId, BoardCardLinkKind.Run, runId.Value, From: $"binding:{plan.Binding.Id.Value}"), ct).ConfigureAwait(false);
        return linked.IsError ? linked.Error : new BoardBindingDispatchEntry(plan.Binding.Id.Value, Dispatched: true, Deduplicated: false, RunId: runId.Value);
    }

    // why: nothing picks a skipped card up later, so the card says it
    private async ValueTask<Result<BoardBindingDispatchEntry>> SayBusy(DispatchPlan plan, LeaseGrant grant, CancellationToken ct)
    {
        var busy = new BoardBindingSettled(plan.CardId, Moved: false, BoardAutoMoveReasons.WorkflowBusy, plan.Binding.Column);
        var said = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingSettled, busy, BoardRunOutcomeRules.Key(plan.CardId, plan.CardVersion)), grant, ct).ConfigureAwait(false);
        return said.IsError
            ? said.Error
            : new BoardBindingDispatchEntry(plan.Binding.Id.Value, Dispatched: false, Deduplicated: true, Code: "skipped", Reason: $"Skipped by concurrency policy for {plan.DedupeKey}");
    }

    // why: a column's workflow that names no concurrency lets the next card wait instead of dropping it (issue 6927); a press on a card is a start by hand and stays as it was
    private static GraphConcurrency ConcurrencyOf(DispatchPlan plan) =>
        plan.Revision.Spec.Concurrency is null && !string.Equals(plan.Event, BoardBindingRules.EventAction, StringComparison.OrdinalIgnoreCase)
            ? GraphConcurrency.Queue
            : GraphConcurrencyParser.Parse(plan.Revision.Spec.Concurrency);

    private static BoardBindingDispatchEntry? SkipEntry(BoardBindingRow binding, BoardBindingDecision decision) =>
        string.Equals(decision.Code, "transition_mismatch", StringComparison.Ordinal)
            ? null : new BoardBindingDispatchEntry(binding.Id.Value, Dispatched: false, Deduplicated: false, decision.Code, decision.Reason);

    private static string BuildTriggerJson(BoardBindingRow binding, BoardCardRow card, string transitionEvent, IReadOnlyDictionary<string, string> inputs, long moveSequence)
    {
        var payload = new JsonObject();
        foreach (var (key, value) in inputs)
        {
            payload[key] = value;
        }

        // why: CardBoundRun.CardOf reads trigger.payload.cardId; always stamp cardId, title, and issueKey so templates and hands-off cancellation bind reliably
        payload["cardId"] = card.Id.Value;
        payload["title"] ??= card.Title;
        if (card.IssueKey is { Length: > 0 } issueKey)
        {
            payload["issueKey"] ??= issueKey;
        }
        var trigger = new JsonObject
        {
            ["kind"] = BoardRunTrigger.Kind,
            ["bindingId"] = binding.Id.Value,
            ["bindingRevision"] = binding.Revision,
            ["event"] = transitionEvent,
            ["column"] = binding.Column,
            ["destination"] = card.Column,
            ["moveSeq"] = moveSequence,
            ["cardId"] = card.Id.Value,
            [CardBoundRun.StampedField] = card.Id.Value,
            ["payload"] = payload,
        };
        if (binding.OutcomeDestination is { Length: > 0 } || binding.Skills is not null)
        {
            trigger[BoardRunTrigger.CardVersionField] = card.Version;   // why: the outcome move (issue 5567) and the skills after the run happen only when nobody moved the card since this version
        }

        return trigger.ToJsonString();
    }

    private sealed record DispatchCandidate(string DedupeKey, IReadOnlyDictionary<string, string> MappedInputs, Core.Graph.WorkflowRecord Record, Core.Graph.WorkflowRevision Revision);
    private sealed record PlanContext(BoardCardRow Card, BoardRow Board, BoardBindingTransition Transition, Dictionary<string, BoardBindings.ActiveWorkflowInfo> ActiveMap);
    private sealed record DispatchBatch(IReadOnlyList<BoardBindingDispatchEntry> ImmediateEntries, IReadOnlyList<DispatchPlan> Plans)
    {
        public List<SkillPlan> Skills { get; init; } = [];

        public bool HasWork => Plans.Count > 0 || Skills.Count > 0;
    }
    private sealed record DispatchPlan(BoardBindingRow Binding, BoardId BoardId, BoardCardId CardId, long CardVersion, string Event, Core.Graph.WorkflowRecord Workflow, Core.Graph.WorkflowRevision Revision, string DedupeKey, string TriggerJson);
}

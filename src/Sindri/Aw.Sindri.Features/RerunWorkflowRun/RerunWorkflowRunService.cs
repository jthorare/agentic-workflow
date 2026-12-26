using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Rerun;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>
/// Re-runs an ended run from one step (Workflows page spec §7.3, P7): a new run of the source run's revision that takes the stored node runs of every step the chosen step does not feed,
/// runs the chosen step and everything after it again, and carries the source run's id in its trigger. Refuses an unknown run (SND-GRAPH-101), a deleted workflow (SND-GRAPH-008),
/// a step the revision lacks or a loop body step (SND-GRAPH-001), a run that has not ended (SND-GRAPH-125), a step before the chosen one that did not succeed (SND-GRAPH-126),
/// a step whose every parent was skipped on a branch nobody took (SND-GRAPH-127), an output the store cut at 64 KB (SND-GRAPH-108) and an input that is not a JSON object or is over 16,000 characters (SND-GRAPH-106).
/// The new run keeps the source run's mode: a test run's re-run is a test run with the same test options. A person or an agent session may re-run it.
/// </summary>
/// <param name="workflows">The workflows and their revisions.</param>
/// <param name="runs">The source run and its node runs; the next occurrence comes from them.</param>
/// <param name="starter">Starts or queues the new run and stores the restored node runs before its walk.</param>
/// <param name="callers">Who asks; a service may not re-run a draft or a pushing 'run_skill' workflow (#4915). Null in a test with no caller.</param>
/// <param name="skills">The loaded skill blocks, to tell which push; null for none.</param>
/// <param name="continuation">Says whether a step may continue its earlier session; without one a continue is refused.</param>
/// <param name="launches">Which run launched the asking session, for the board card the new run takes. Null in a test with no caller.</param>
internal sealed class RerunWorkflowRunService(IWorkflowStore workflows, IWorkflowRunStore runs, IGraphRunStarter starter, ICallerContextAccessor? callers = null, ISkillBlocks? skills = null, IGraphLaunchRuns? launches = null, RerunContinuation? continuation = null) : IService<RerunWorkflowRunRequest, RerunWorkflowRunResponse>
{
    private const int Attempts = 50;

    // why: steps put the input into an agent's prompt as '{{trigger.input}}', so it is limited here, where it enters
    /// <summary>The most characters a re-run's input can have.</summary>
    internal const int MaxInput = 16_000;

    /// <summary>How the input's length is counted: as the prompt reads it, without the escapes a client's encoder added.</summary>
    internal static JsonSerializerOptions AsRead { get; } = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly RerunContinuation _continuation = continuation ?? new RerunContinuation(runs);

    // one continuation is checked and started at a time, or two calls could both see the step free and put two agents in one worktree
    private static readonly SemaphoreSlim _continuing = new(1, 1);

    public async ValueTask<Result<RerunWorkflowRunResponse>> Handle(RerunWorkflowRunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = Input(request.Input);
        var source = input.IsError ? input.Error : await runs.Get(request.Run, cancellationToken).ConfigureAwait(false);
        if (source.IsError)
        {
            return source.Error;
        }

        if (source.Value.Status is WorkflowRunStatus.Queued or WorkflowRunStatus.Running or WorkflowRunStatus.Waiting)
        {
            return SindriErrors.GraphRerunNotEnded.With($"'{request.Run.Value}' is {source.Value.Status}; wait for it to end or cancel it first");
        }

        var plan = await Prepare(source.Value, request.FromNode, cancellationToken).ConfigureAwait(false);
        if (plan.IsError)
        {
            return plan.Error;
        }

        if (!request.Continue)
        {
            return await Start(request, source.Value, plan.Value, new Inputs(input.Value, Continued: null), cancellationToken).ConfigureAwait(false);
        }

        await _continuing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var continued = await _continuation.Check(source.Value, plan.Value.Spec, request.FromNode, Answered(request, input.Value), cancellationToken).ConfigureAwait(false);
            return continued.IsError ? continued.Error : await Start(request, source.Value, plan.Value, new Inputs(input.Value, continued.Value), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _continuing.Release();
        }
    }

    private async ValueTask<Result<RerunPlanned>> Prepare(WorkflowRun source, string fromNode, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        if (listed.Value.FirstOrDefault(r => r.Id == source.WorkflowId) is not { } record)
        {
            return SindriErrors.GraphNotFound.With("the run's workflow was deleted; its runs open read-only");
        }

        var revision = await workflows.GetRevision(source.WorkflowId, source.Revision, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return revision.Error;
        }

        var rows = await runs.NodeRuns(source.Id, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var spec = revision.Value.Spec;
        if (!NodeId.TryFrom(fromNode, out var from) || spec.Nodes.All(n => n.Id != from))
        {
            return SindriErrors.GraphInvalid.With($"revision {source.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)} has no step '{fromNode}'");
        }

        var restored = RerunPlan.Restored(spec, from, rows.Value);
        var refused = SkillRefusal(spec, record.ActiveRevision != source.Revision) ?? RerunRefusals.Refusal(spec, from, restored, rows.Value);
        return refused is { } error ? error : RerunRefusals.Split(record, spec, from, restored, rows.Value);
    }

    private async ValueTask<Result<RerunWorkflowRunResponse>> Start(RerunWorkflowRunRequest request, WorkflowRun source, RerunPlanned plan, Inputs inputs, CancellationToken cancellationToken)
    {
        // why: the live count can't see test runs, so a test re-run numbered there would take the number the next live run needs; it counts in the test band, as every test run does.
        var next = string.Equals(source.Mode, WorkflowRunMode.Test, StringComparison.Ordinal)
            ? await runs.NextTestOccurrence(source.WorkflowId, source.Revision, cancellationToken).ConfigureAwait(false)
            : await WorkflowRunNumbers.Next(runs, source.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (next.IsError)
        {
            return next.Error;
        }

        var trigger = await Bound(RerunTrigger.Build(request, source, inputs.Input, inputs.Continued), cancellationToken).ConfigureAwait(false);
        if (trigger.IsError)
        {
            return trigger.Error;
        }

        var concurrency = Concurrency(plan.Spec.Concurrency);
        var occurrence = next.Value;
        // why: manual runs and re-runs share one count (WorkflowRunNumbers), but two starts at once read the same number (hashed connection and call runs start at 100,000,000 and never hold a counted one, so only that race takes it); the starter refuses a used id with SND-GRAPH-100 and the next number is tried.
        for (var attempt = 0; attempt < Attempts; attempt++, occurrence++)
        {
            var id = WorkflowRunId.Of(plan.Record.Slug, source.Revision, occurrence);
            var restored = plan.Rows.Select(r => r with { RunId = id }).ToList();
            // why: a re-run keeps the source run's mode and test options, so re-running a test never makes a live run that launches agents and pushes (#5218).
            var start = new GraphStartRequest(source.WorkflowId, plan.Record.Slug, source.Revision, occurrence, trigger.Value, concurrency, source.Mode, restored, source.TestOptions);
            var started = await starter.Start(start, cancellationToken).ConfigureAwait(false);
            if (started.IsSuccess)
            {
                return Answer(started.Value, request.Run, plan);
            }

            if (started.Error.Code != SindriErrors.GraphRunIdTaken.Code)
            {
                return started.Error;
            }
        }

        return SindriErrors.GraphRunIdTaken.With("no free run number after 50 tries");
    }

    // why: a session of a card-bound run takes that card (boards spec REQ-9), so it cannot re-run a run bound to another card; the owner, the Mate and an unbound session keep the source run's card.
    private async ValueTask<Result<string>> Bound(JsonObject trigger, CancellationToken cancellationToken)
    {
        var json = trigger.ToJsonString();
        if (launches is null || callers?.Current is not { IsMate: false, Launch: { } launch })
        {
            return json;
        }

        var launching = await launches.RunOf(launch, cancellationToken).ConfigureAwait(false);
        if (launching.IsError || launching.Value is not { } run)
        {
            return launching.IsError ? launching.Error : await BoundToOwnCard(launches, trigger, json, launch, cancellationToken).ConfigureAwait(false);
        }

        var parent = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        return parent.IsError ? parent.Error : ApplySessionCard(trigger, json, parent.Value);
    }

    // why: a card's own agent takes its card too; no graph run launched it
    private static async ValueTask<Result<string>> BoundToOwnCard(IGraphLaunchRuns launches, JsonObject trigger, string json, LaunchId launch, CancellationToken cancellationToken)
    {
        var card = await launches.CardOf(launch, cancellationToken).ConfigureAwait(false);
        if (card.IsError || card.Value is not { } own)
        {
            return card.IsError ? card.Error : json;
        }

        if (CardBoundRun.CardOf(json) is { } asked && asked != own)
        {
            return AnotherCard(own, asked);
        }

        CardBoundRun.Bind(trigger, own);
        return trigger.ToJsonString();
    }

    private static Error AnotherCard(BoardCardId own, BoardCardId asked) =>
        SindriErrors.CardHandsOff.With($"This session belongs to the card {own.Value} and cannot re-run a run of another card ({asked.Value}).");

    private static Result<string> ApplySessionCard(JsonObject trigger, string json, WorkflowRun parent)
    {
        if (CardBoundRun.CardOf(parent.Trigger) is { } own && CardBoundRun.CardOf(json) is { } asked && asked != own)
        {
            return AnotherCard(own, asked);
        }

        CardBoundRun.Inherit(trigger, parent);
        return trigger.ToJsonString();
    }

    // the owner's answer to the question a stopped step ended with; null from anyone else. The home Mate is an agent, though its actor reads as a person's
    private static string? Answered(RerunWorkflowRunRequest request, JsonObject? input) =>
        BoardAutoChain.IsPerson(request.By) && !string.Equals(request.By, "human:mate", StringComparison.Ordinal) && input?["answer"] is JsonValue value && value.TryGetValue<string>(out var answer) && !string.IsNullOrWhiteSpace(answer)
            ? answer
            : null;

    private static Result<JsonObject?> Input(string? text)
    {
        if (text is null)
        {
            return (JsonObject?)null;
        }

        try
        {
            if (JsonNode.Parse(text) is not JsonObject input)
            {
                return SindriErrors.GraphBadPayload.With("the input is valid JSON but not an object");
            }

            // why: the HTTP route hands over text with every non-ASCII letter and quote as '\uXXXX', so the length is counted as the prompt reads it
            return input.ToJsonString(AsRead).Length > MaxInput
                ? SindriErrors.GraphBadPayload.With($"the input is longer than {MaxInput.ToString(System.Globalization.CultureInfo.InvariantCulture)} characters; shorten it")
                : input;
        }
        catch (JsonException e)
        {
            return SindriErrors.GraphBadPayload.With($"the input is not valid JSON: {e.Message}");
        }
    }

    private static Result<RerunWorkflowRunResponse> Answer(GraphStart start, WorkflowRunId source, RerunPlanned plan) => start.Kind switch
    {
        GraphStartKind.Started => new RerunWorkflowRunResponse(start.RunId, "started", source, Names(plan.Restored), Names(plan.Again)),
        GraphStartKind.Queued => new RerunWorkflowRunResponse(start.RunId, "queued", source, Names(plan.Restored), Names(plan.Again)),
        GraphStartKind.Skipped => new RerunWorkflowRunResponse(start.RunId, "skipped", source, [], []),
        _ => throw new ArgumentOutOfRangeException(nameof(start)),
    };

    private static List<string> Names(IReadOnlyList<NodeId> ids) => [.. ids.Select(static i => i.Value)];

    private static GraphConcurrency Concurrency(string? mode) => mode switch
    {
        "queue" => GraphConcurrency.Queue,
        "unlimited" => GraphConcurrency.Unlimited,
        _ => GraphConcurrency.OnePerWorkflow,
    };

    // why: D7 holds on every start path (#4915)
    private Error? SkillRefusal(GraphSpec spec, bool draft) =>
        callers?.Current is { IsMate: true }
            ? null
            : RunSkillStartGuard.Refusal(spec, callers?.Current?.Class, draft, Pushes) is { } reason ? SindriErrors.AuthRefused.With(reason) : null;

    private bool Pushes(string id) => skills?.Loaded.Any(b => string.Equals(b.Manifest.Name, id, StringComparison.Ordinal) && b.Manifest.Pushes) == true;

    private sealed record Inputs(JsonObject? Input, JsonObject? Continued);
}

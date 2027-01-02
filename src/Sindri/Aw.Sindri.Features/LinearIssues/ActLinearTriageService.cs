using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Acts on a Linear triage issue (POST /sindri/linear/triage/{key}/act, #5249): takes a person or an agent session (SND-AUTH-002 otherwise),
/// validates <see cref="LinearClientId"/> for idempotency, optionally writes state through to Linear, persists a pending
/// receipt before starting 'bug-to-pr' with fenced untrusted issue data for 'accept_and_start' (never auto-closing or
/// auto-merging), adds a card to the dedicated Triage board for 'send_to_board', and records the final outcome.
/// </summary>
internal sealed class ActLinearTriageService(
    ICallerContextAccessor callers,
    ILinearIssueFacts facts,
    ILinearTriageStore store,
    LinearTriageWriter linearWriter,
    LinearTriageDispatcher dispatcher,
    TimeProvider clock) : IService<ActLinearTriageRequest, ActLinearTriageResponse>
{
    private const int DefaultSnoozeHours = 24;
    private const string ManualActor = "owner:triage";
    private const string PendingStatus = "pending";

    public async ValueTask<Result<ActLinearTriageResponse>> Handle(ActLinearTriageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessPaired(callers, "Triaging a Linear issue") is { } refused)
        {
            return refused;
        }

        var validated = Validate(request);
        if (validated.IsError)
        {
            return validated.Error;
        }

        var (key, clientId) = validated.Value;
        var state = await store.Read(cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        if (Replay(state.Value, key.ToString(), clientId.Value, request.Action) is { } replayed)
        {
            return replayed;
        }

        return await Execute(request, key, clientId.Value, cancellationToken).ConfigureAwait(false);
    }

    private static Result<(LinearIssueKey Key, LinearClientId ClientId)> Validate(ActLinearTriageRequest request)
    {
        var key = LinearIssueKey.Parse(request.Key);
        if (key.IsError)
        {
            return SindriErrors.InvalidInput.With(key.Error.Message);
        }

        var client = LinearClientId.Parse(request.ClientId);
        if (client.IsError)
        {
            return SindriErrors.InvalidInput.With(client.Error.Message);
        }

        if (!LinearTriageActionKind.IsKnown(request.Action))
        {
            return SindriErrors.InvalidInput.With($"'{request.Action}' is not a triage action (use accept, accept_and_start, send_to_board, decline, duplicate or snooze)");
        }

        return (key.Value, client.Value);
    }

    private static ActLinearTriageResponse? Replay(LinearTriageStateSnapshot state, string issueKey, string clientId, string action)
    {
        if (state.Receipts.TryGetValue(clientId, out var prior)
            && string.Equals(prior.IssueKey, issueKey, StringComparison.OrdinalIgnoreCase))
        {
            return new ActLinearTriageResponse("replayed", prior.IssueKey, prior.Action, prior.ClientKey, prior.SyncedToLinear, prior.RunRef, prior.WorkflowStatus, prior.Message);
        }

        return string.Equals(action, LinearTriageActionKind.AcceptAndStart, StringComparison.Ordinal)
            ? ReplayExistingStart(state, issueKey, clientId)
            : null;
    }

    private static ActLinearTriageResponse? ReplayExistingStart(LinearTriageStateSnapshot state, string issueKey, string clientId)
    {
        if (!state.Decisions.TryGetValue(issueKey, out var decision)
            || !string.Equals(decision.Action, LinearTriageActionKind.AcceptAndStart, StringComparison.Ordinal))
        {
            return null;
        }

        var priorStatus = state.Receipts.Values
            .Where(r => string.Equals(r.IssueKey, issueKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(r.Action, LinearTriageActionKind.AcceptAndStart, StringComparison.Ordinal)
                && string.Equals(r.RunRef, decision.RunRef, StringComparison.Ordinal))
            .OrderByDescending(static r => r.RecordedAt)
            .FirstOrDefault()
            ?.WorkflowStatus;
        var status = priorStatus ?? (decision.RunRef is not null ? "started" : PendingStatus);
        return new ActLinearTriageResponse("replayed", decision.IssueKey, decision.Action, clientId, decision.SyncedToLinear, decision.RunRef, status, decision.Message);
    }

    private async ValueTask<Result<ActLinearTriageResponse>> Execute(ActLinearTriageRequest request, LinearIssueKey key, string clientId, CancellationToken cancellationToken)
    {
        var detail = await facts.Detail(key.ToString(), cancellationToken).ConfigureAwait(false);
        if (detail.IsError)
        {
            return detail.Error;
        }

        if (detail.Value is not { } issue)
        {
            return LinearHubErrors.IssueNotFound.With($"{key} isn't stored in Linear triage (fix: wait for the next sync or refresh)");
        }

        var pushed = await linearWriter.TryPushState(key, request.Action, clientId, cancellationToken).ConfigureAwait(false);
        if (pushed.IsError)
        {
            return pushed.Error;
        }

        return request.Action switch
        {
            LinearTriageActionKind.AcceptAndStart => await AcceptAndStart(request, issue, clientId, pushed.Value, cancellationToken).ConfigureAwait(false),
            LinearTriageActionKind.SendToBoard => await SendToBoard(request, issue, clientId, pushed.Value, cancellationToken).ConfigureAwait(false),
            _ => await Persist(new PersistArgs(request, key.ToString(), clientId, pushed.Value, new StartOutcome(RunId: null, Status: null, BoardTriageSettings.DefaultWorkflowSlug)), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false),
        };
    }

    private async ValueTask<Result<ActLinearTriageResponse>> AcceptAndStart(
        ActLinearTriageRequest request,
        LinearIssueDetailFacts issue,
        string clientId,
        bool syncedToLinear,
        CancellationToken cancellationToken)
    {
        var (slug, repo, boardId) = await dispatcher.LoadStartConfig(issue.Row.Team, request.Repo, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var pending = await Persist(new PersistArgs(request, issue.Row.Key, clientId, syncedToLinear, new StartOutcome(RunId: null, Status: PendingStatus, slug)), now, cancellationToken).ConfigureAwait(false);
        if (pending.IsError)
        {
            return pending.Error;
        }

        var payload = BuildManualPayload(issue, repo, boardId, clientId);
        var run = await dispatcher.StartWorkflow(slug, payload, ManualActor, cancellationToken).ConfigureAwait(false);
        return run.IsError
            ? run.Error
            : await Persist(new PersistArgs(request, issue.Row.Key, clientId, syncedToLinear, new StartOutcome(run.Value.RunId, run.Value.Status, slug)), now, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ActLinearTriageResponse>> SendToBoard(
        ActLinearTriageRequest request,
        LinearIssueDetailFacts issue,
        string clientId,
        bool syncedToLinear,
        CancellationToken cancellationToken)
    {
        var added = await dispatcher.SendToBoard(issue.Row, request.Repo, cancellationToken).ConfigureAwait(false);
        if (added.IsError)
        {
            return added.Error;
        }

        var runId = added.Value.DispatchedRun?.Value;
        var outcome = new StartOutcome(runId, runId is not null ? "started" : null, BoardTriageSettings.DefaultWorkflowSlug, added.Value);
        return await Persist(new PersistArgs(request, issue.Row.Key, clientId, syncedToLinear, outcome), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ActLinearTriageResponse>> Persist(PersistArgs args, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var snoozeHours = args.Request.SnoozeHours is > 0 ? args.Request.SnoozeHours.Value : DefaultSnoozeHours;
        DateTimeOffset? snoozeUntil = string.Equals(args.Request.Action, LinearTriageActionKind.Snooze, StringComparison.Ordinal)
            ? now.AddHours(snoozeHours)
            : null;
        var message = Summary(args.Request.Action, args.Key, args.Request.DuplicateOf, snoozeHours, args.Workflow);
        var record = new LinearTriageRecord(args.Key, args.Request.Action, now, snoozeUntil, args.Request.DuplicateOf, args.Workflow.RunId, args.SyncedToLinear, message);
        var receipt = new LinearTriageReceipt(args.ClientId, args.Key, args.Request.Action, args.SyncedToLinear, args.Workflow.RunId, args.Workflow.Status, message, now);
        var saved = await store.RecordAction(record, receipt, cancellationToken).ConfigureAwait(false);
        return saved.IsError
            ? saved.Error
            : new ActLinearTriageResponse("applied", args.Key, args.Request.Action, args.ClientId, args.SyncedToLinear, args.Workflow.RunId, args.Workflow.Status, message);
    }

    private static string BuildManualPayload(LinearIssueDetailFacts issue, string? repo, string? boardId, string clientId)
    {
        var row = issue.Row;
        var payload = new JsonObject
        {
            ["source"] = "linear_manual_triage",
            ["clientId"] = clientId,
            ["issueKey"] = row.Key,
            ["issueRecord"] = row.Record,
            ["teamKey"] = row.Team.Key,
            ["url"] = row.Url ?? string.Empty,
            ["title"] = UntrustedFence.Wrap("linear:issue", author: null, row.Title),
            ["description"] = UntrustedFence.Wrap("linear:issue", author: null, issue.Description),
            ["autoClose"] = false,
            ["autoMerge"] = false,
            ["trust"] = "untrusted",
        };
        if (repo is not null)
        {
            payload["repo"] = repo;
        }

        if (!string.IsNullOrWhiteSpace(boardId))
        {
            payload["boardId"] = boardId.Trim();
        }

        return payload.ToJsonString();
    }

    private static string Summary(string action, string key, string? duplicateOf, int snoozeHours, StartOutcome workflow) => action switch
    {
        LinearTriageActionKind.Accept => $"Accepted {key}",
        LinearTriageActionKind.AcceptAndStart => AcceptAndStartSummary(key, workflow),
        LinearTriageActionKind.SendToBoard => SendToBoardSummary(key, workflow.Board),
        LinearTriageActionKind.Decline => $"Declined {key}",
        LinearTriageActionKind.Duplicate => string.IsNullOrWhiteSpace(duplicateOf) ? $"Marked {key} as duplicate" : $"Marked {key} duplicate of {duplicateOf.Trim()}",
        LinearTriageActionKind.Snooze => string.Create(CultureInfo.InvariantCulture, $"Snoozed {key} for {snoozeHours}h"),
        _ => $"Updated {key}",
    };

    private static string AcceptAndStartSummary(string key, StartOutcome workflow) => workflow.RunId is { } run
        ? $"Accepted {key} · started {workflow.Slug} ({run})"
        : string.Equals(workflow.Status, PendingStatus, StringComparison.Ordinal)
            ? $"Accepted {key} · starting {workflow.Slug}"
            : $"Accepted {key} · activate '{workflow.Slug}' to auto-run it";

    private static string SendToBoardSummary(string key, TriageBoardCardAdded? added) => added is null
        ? $"Added {key} to Triage board"
        : added.DispatchedRun is { } run
            ? $"Added {key} to {added.BoardName} board ({added.Column}) · started {run.Value}"
            : $"Added {key} to {added.BoardName} board ({added.Column})";

    private sealed record StartOutcome(string? RunId, string? Status, string Slug, TriageBoardCardAdded? Board = null);

    private sealed record PersistArgs(ActLinearTriageRequest Request, string Key, string ClientId, bool SyncedToLinear, StartOutcome Workflow);
}

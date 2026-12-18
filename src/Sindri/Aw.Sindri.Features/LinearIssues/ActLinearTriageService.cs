using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Acts on a Linear triage issue (POST /sindri/linear/triage/{key}/act, #5249): enforces owner-only caller (SND-AUTH-002),
/// validates <see cref="LinearClientId"/> for idempotency, optionally writes state through to Linear, starts 'bug-to-pr' with
/// fenced untrusted issue data for 'accept_and_start' (never auto-closing or auto-merging), and records the outcome.
/// </summary>
internal sealed class ActLinearTriageService(
    ICallerContextAccessor callers,
    ILinearIssueFacts facts,
    ILinearTriageStore store,
    LinearTriageWriter linearWriter,
    LinearTriageWorkflowStarter starter,
    IApprovedProfile profiles,
    TimeProvider clock) : IService<ActLinearTriageRequest, ActLinearTriageResponse>
{
    private const int DefaultSnoozeHours = 24;
    private const string ManualActor = "owner:triage";

    public async ValueTask<Result<ActLinearTriageResponse>> Handle(ActLinearTriageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Triaging a Linear issue") is { } refused)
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

        if (Replay(state.Value, key.ToString(), clientId.Value) is { } replayed)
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
            return SindriErrors.InvalidInput.With($"'{request.Action}' is not a triage action (use accept, accept_and_start, decline, duplicate or snooze)");
        }

        return (key.Value, client.Value);
    }

    private static ActLinearTriageResponse? Replay(LinearTriageStateSnapshot state, string issueKey, string clientId) =>
        state.Receipts.TryGetValue(clientId, out var prior) && string.Equals(prior.IssueKey, issueKey, StringComparison.OrdinalIgnoreCase)
            ? new ActLinearTriageResponse("replayed", prior.IssueKey, prior.Action, prior.ClientKey, prior.SyncedToLinear, prior.RunRef, prior.WorkflowStatus, prior.Message)
            : null;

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

        var started = string.Equals(request.Action, LinearTriageActionKind.AcceptAndStart, StringComparison.Ordinal)
            ? await StartBugToPr(issue, request.Repo, cancellationToken).ConfigureAwait(false)
            : new StartOutcome(RunId: null, Status: null, BoardTriageSettings.DefaultWorkflowSlug);
        if (started.IsError)
        {
            return started.Error;
        }

        return await Persist(new PersistArgs(request, key.ToString(), clientId, pushed.Value, started.Value), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<StartOutcome>> StartBugToPr(
        LinearIssueDetailFacts issue,
        string? repoOverride,
        CancellationToken cancellationToken)
    {
        var loaded = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        var profile = loaded.IsSuccess ? loaded.Value?.Profile : null;
        var triage = profile?.Boards?.Triage;
        var slugText = triage?.EffectiveWorkflowSlug ?? BoardTriageSettings.DefaultWorkflowSlug;
        var repo = ResolveRepo(repoOverride, triage, profile, issue.Row.Team.Key);
        var payload = BuildManualPayload(issue, repo, triage?.Board);
        var run = await starter.StartActive(slugText, payload, ManualActor, cancellationToken).ConfigureAwait(false);
        return run.IsError ? run.Error : new StartOutcome(run.Value.RunId, run.Value.Status, slugText);
    }

    private async ValueTask<Result<ActLinearTriageResponse>> Persist(PersistArgs args, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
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

    private static string? ResolveRepo(string? repoOverride, BoardTriageSettings? triage, SindriProfile? profile, string teamKey)
    {
        if (!string.IsNullOrWhiteSpace(repoOverride))
        {
            return repoOverride.Trim();
        }

        if (triage?.TeamRepos is { Count: > 0 } map && map.TryGetValue(teamKey, out var mapped) && !string.IsNullOrWhiteSpace(mapped))
        {
            return mapped.Trim();
        }

        if (!string.IsNullOrWhiteSpace(triage?.DefaultRepo))
        {
            return triage.DefaultRepo.Trim();
        }

        return profile?.Repos is { Count: 1 } repos ? repos[0].Name : null;
    }

    private static string BuildManualPayload(LinearIssueDetailFacts issue, string? repo, string? boardId)
    {
        var row = issue.Row;
        var payload = new JsonObject
        {
            ["source"] = "linear_manual_triage",
            ["issueKey"] = row.Key,
            ["issueRecord"] = row.Record,
            ["teamKey"] = row.Team.Key,
            ["url"] = row.Url ?? string.Empty,
            ["title"] = OnCallIntakeRules.FenceUntrusted("linear:issue", row.Title),
            ["description"] = OnCallIntakeRules.FenceUntrusted("linear:issue", issue.Description),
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
        LinearTriageActionKind.AcceptAndStart when workflow.RunId is { } run => $"Accepted {key} · started {workflow.Slug} ({run})",
        LinearTriageActionKind.AcceptAndStart => $"Accepted {key} · activate '{workflow.Slug}' to auto-run it",
        LinearTriageActionKind.Decline => $"Declined {key}",
        LinearTriageActionKind.Duplicate => string.IsNullOrWhiteSpace(duplicateOf) ? $"Marked {key} as duplicate" : $"Marked {key} duplicate of {duplicateOf.Trim()}",
        LinearTriageActionKind.Snooze => string.Create(CultureInfo.InvariantCulture, $"Snoozed {key} for {snoozeHours}h"),
        _ => $"Updated {key}",
    };

    private sealed record StartOutcome(string? RunId, string? Status, string Slug);

    private sealed record PersistArgs(ActLinearTriageRequest Request, string Key, string ClientId, bool SyncedToLinear, StartOutcome Workflow);
}

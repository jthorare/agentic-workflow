using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Linear;

/// <summary>
/// Pure on-call Linear intake rules (#5249): checks immutable IDs, baseline, deduplication, current owner/label/state recheck,
/// deterministic repo resolution (escalating ambiguity instead of guessing), and builds an untrusted-fenced trigger payload
/// with autoClose=false and autoMerge=false.
/// </summary>
public static class OnCallIntakeRules
{
    private static readonly string[] _terminalStateTypes = ["completed", "canceled"];

    /// <summary>Evaluates one polled Linear event against the on-call triage settings and current issue state.</summary>
    /// <param name="candidate">The event and current issue state snapshot.</param>
    /// <param name="context">The profile config, viewer, baseline flag, and seen deliveries.</param>
    /// <param name="fence">Wraps untrusted Linear text with a source tag (for example <c language="text">UntrustedFence.Wrap</c>).</param>
    /// <returns>Start, Skip, or Escalate with its reason and fenced payload.</returns>
    public static OnCallIntakeDecision Evaluate(
        OnCallIntakeCandidate candidate,
        OnCallIntakeContext context,
        Func<string, string, string> fence)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(fence);
        if (context.Settings is not { IsEnabled: true } settings)
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "disabled");
        }

        if (!context.Baselined)
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "baseline_pending");
        }

        if (IsDuplicate(candidate, context.SeenDeliveries))
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "duplicate");
        }

        return EvaluateLiveState(candidate, settings, context, fence);
    }

    /// <summary>Returns the per-issue deduplication key so assignment and label events for one issue act at most once.</summary>
    /// <param name="issueRef">Immutable Linear issue ID.</param>
    /// <returns>The stable per-issue deduplication key.</returns>
    public static string IssueDeliveryKey(string issueRef)
    {
        ArgumentNullException.ThrowIfNull(issueRef);
        return string.Concat("issue:", issueRef);
    }

    /// <summary>Resolves the destination repository for a Linear issue from team mapping, default repo, or a single profile repo.</summary>
    /// <param name="settings">The profile's 'boards.triage' block, or null.</param>
    /// <param name="teamRef">Immutable Linear team ID (may be empty when only the team key is known).</param>
    /// <param name="teamKey">Linear team key (for example 'ENG').</param>
    /// <param name="profileRepos">Repository names configured in the Sindri profile.</param>
    /// <returns>The resolved repository name, or null when ambiguous or unconfigured.</returns>
    public static string? ResolveRepo(BoardTriageSettings? settings, string teamRef, string teamKey, IReadOnlyList<string> profileRepos)
    {
        ArgumentNullException.ThrowIfNull(teamRef);
        ArgumentNullException.ThrowIfNull(teamKey);
        ArgumentNullException.ThrowIfNull(profileRepos);
        if (MappedRepo(settings?.TeamRepos, teamRef, teamKey) is { } mapped)
        {
            return mapped;
        }

        if (!string.IsNullOrWhiteSpace(settings?.DefaultRepo))
        {
            return settings.DefaultRepo.Trim();
        }

        return profileRepos.Count == 1 && !string.IsNullOrWhiteSpace(profileRepos[0]) ? profileRepos[0].Trim() : null;
    }

    private static bool IsDuplicate(OnCallIntakeCandidate candidate, IReadOnlySet<string> seen) =>
        seen.Contains(candidate.DeliveryKey)
        || (!string.IsNullOrWhiteSpace(candidate.IssueRef) && seen.Contains(IssueDeliveryKey(candidate.IssueRef)));

    private static OnCallIntakeDecision EvaluateLiveState(
        OnCallIntakeCandidate candidate,
        BoardTriageSettings settings,
        OnCallIntakeContext context,
        Func<string, string, string> fence)
    {
        var targetAssignee = FirstNonEmpty(settings.Assignee, context.Viewer);
        if (targetAssignee is null)
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "no_assignee");
        }

        if (EventSkipReason(candidate, settings, targetAssignee) is { } eventSkip)
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, eventSkip);
        }

        if (!string.Equals(candidate.CurrentAssignee, targetAssignee, StringComparison.Ordinal))
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "reassigned_away");
        }

        if (!HasBugLabel(candidate, settings))
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "missing_bug_label");
        }

        if (!StateAllowed(candidate, settings))
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "state_not_allowed");
        }

        var repo = ResolveRepo(settings, candidate.TeamRef, candidate.TeamKey, context.ProfileRepos);
        if (repo is null)
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Escalate, "ambiguous_repo");
        }

        return new OnCallIntakeDecision(OnCallIntakeOutcome.Start, "matched", repo, settings.EffectiveWorkflowSlug, BuildPayload(candidate, settings, repo, fence));
    }

    private static string? EventSkipReason(OnCallIntakeCandidate candidate, BoardTriageSettings settings, string targetAssignee)
    {
        if (string.Equals(candidate.EventKind, EventKind.LinearIssueAssigned.Key, StringComparison.Ordinal))
        {
            return string.Equals(candidate.ToAssignee, targetAssignee, StringComparison.Ordinal) ? null : "assigned_to_other";
        }

        if (string.Equals(candidate.EventKind, EventKind.LinearIssueLabeled.Key, StringComparison.Ordinal))
        {
            return !string.IsNullOrWhiteSpace(settings.BugLabel) && string.Equals(candidate.AddedLabel, settings.BugLabel, StringComparison.Ordinal)
                ? null
                : "other_label";
        }

        return "unsupported_event";
    }

    private static bool HasBugLabel(OnCallIntakeCandidate candidate, BoardTriageSettings settings) =>
        string.IsNullOrWhiteSpace(settings.BugLabel)
        || candidate.CurrentLabels.Contains(settings.BugLabel, StringComparer.Ordinal);

    private static bool StateAllowed(OnCallIntakeCandidate candidate, BoardTriageSettings settings)
    {
        if (settings.AllowedStates is { Count: > 0 } ids)
        {
            return candidate.CurrentState is { } id && ids.Contains(id, StringComparer.Ordinal);
        }

        if (settings.AllowedStateTypes is { Count: > 0 } types)
        {
            return candidate.CurrentStateType is { } type && types.Contains(type, StringComparer.OrdinalIgnoreCase);
        }

        return candidate.CurrentStateType is null || !_terminalStateTypes.Contains(candidate.CurrentStateType, StringComparer.OrdinalIgnoreCase);
    }

    private static string? MappedRepo(IReadOnlyDictionary<string, string>? map, string teamRef, string teamKey) =>
        map is { Count: > 0 } ? LookupRepo(map, teamRef) ?? LookupRepo(map, teamKey) : null;

    private static string? LookupRepo(IReadOnlyDictionary<string, string> map, string key) =>
        !string.IsNullOrWhiteSpace(key) && map.TryGetValue(key, out var repo) && !string.IsNullOrWhiteSpace(repo)
            ? repo.Trim()
            : null;

    private static string BuildPayload(
        OnCallIntakeCandidate candidate,
        BoardTriageSettings settings,
        string repo,
        Func<string, string, string> fence)
    {
        var payload = new JsonObject
        {
            ["source"] = "linear_oncall_triage",
            ["deliveryKey"] = candidate.DeliveryKey,
            ["issueId"] = candidate.IssueRef,
            ["issueKey"] = candidate.Identifier,
            ["teamId"] = candidate.TeamRef,
            ["teamKey"] = candidate.TeamKey,
            ["url"] = candidate.Url,
            ["repo"] = repo,
            ["title"] = fence("linear:issue", candidate.Title),
            ["description"] = fence("linear:issue", candidate.Description ?? string.Empty),
            ["occurredAt"] = candidate.OccurredAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            ["autoClose"] = false,
            ["autoMerge"] = false,
            ["trust"] = "untrusted",
        };
        if (!string.IsNullOrWhiteSpace(settings.Board))
        {
            payload["boardId"] = settings.Board.Trim();
        }

        return payload.ToJsonString();
    }

    private static string? FirstNonEmpty(string? first, string? second) =>
        !string.IsNullOrWhiteSpace(first) ? first.Trim() : !string.IsNullOrWhiteSpace(second) ? second.Trim() : null;
}

using System.Globalization;
using System.Text;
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
    /// <returns>Start, Skip, or Escalate with its reason and fenced payload.</returns>
    public static OnCallIntakeDecision Evaluate(OnCallIntakeCandidate candidate, OnCallIntakeContext context)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(context);
        if (context.Settings is not { IsEnabled: true } settings)
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "disabled");
        }

        if (!context.Baselined)
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "baseline_pending");
        }

        if (context.SeenDeliveries.Contains(candidate.DeliveryKey))
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Skip, "duplicate");
        }

        return EvaluateLiveState(candidate, settings, context);
    }

    /// <summary>Wraps untrusted Linear text in an escaped &lt;untrusted&gt; fence so embedded tags cannot break out.</summary>
    /// <param name="source">Source tag (for example 'linear:issue').</param>
    /// <param name="text">Raw untrusted text.</param>
    /// <returns>The fenced text.</returns>
    public static string FenceUntrusted(string source, string text)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(text);
        return new StringBuilder("<untrusted source=\"")
            .Append(Escape(source))
            .Append("\">")
            .Append(Escape(text))
            .Append("</untrusted>")
            .ToString();
    }

    private static OnCallIntakeDecision EvaluateLiveState(OnCallIntakeCandidate candidate, BoardTriageSettings settings, OnCallIntakeContext context)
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

        var repo = ResolveRepo(candidate, settings, context.ProfileRepos);
        if (repo is null)
        {
            return new OnCallIntakeDecision(OnCallIntakeOutcome.Escalate, "ambiguous_repo");
        }

        return new OnCallIntakeDecision(OnCallIntakeOutcome.Start, "matched", repo, settings.EffectiveWorkflowSlug, BuildPayload(candidate, settings, repo));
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

    private static string? ResolveRepo(OnCallIntakeCandidate candidate, BoardTriageSettings settings, IReadOnlyList<string> profileRepos)
    {
        if (settings.TeamRepos is { Count: > 0 } map)
        {
            if (map.TryGetValue(candidate.TeamRef, out var byId) && !string.IsNullOrWhiteSpace(byId))
            {
                return byId.Trim();
            }

            if (map.TryGetValue(candidate.TeamKey, out var byKey) && !string.IsNullOrWhiteSpace(byKey))
            {
                return byKey.Trim();
            }
        }

        if (!string.IsNullOrWhiteSpace(settings.DefaultRepo))
        {
            return settings.DefaultRepo.Trim();
        }

        return profileRepos.Count == 1 && !string.IsNullOrWhiteSpace(profileRepos[0]) ? profileRepos[0].Trim() : null;
    }

    private static string BuildPayload(OnCallIntakeCandidate candidate, BoardTriageSettings settings, string repo)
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
            ["title"] = FenceUntrusted("linear:issue", candidate.Title),
            ["description"] = FenceUntrusted("linear:issue", candidate.Description ?? string.Empty),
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

    private static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);
}

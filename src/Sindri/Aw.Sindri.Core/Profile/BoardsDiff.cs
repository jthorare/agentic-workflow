using System.Globalization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'boards:' key paths a profile sets, for 'profile approve' to compare. An absent key has no path, so adding one shows as a change.</summary>
internal static class BoardsDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(BoardSettings? boards)
    {
        if (boards is null)
        {
            yield break;
        }

        foreach (var pair in PrSyncKeys(boards.PrSync))
        {
            yield return pair;
        }

        foreach (var pair in TriageKeys(boards.Triage))
        {
            yield return pair;
        }

        if (boards.TrustedIssueAuthors is { } issueAuthors)
        {
            yield return ("boards.trustedIssueAuthors", string.Join(',', issueAuthors));
        }

        foreach (var pair in AgentKeys(boards))
        {
            yield return pair;
        }

        if (boards.Babysitter?.AllowedReviewers is { } reviewers)
        {
            yield return ("boards.babysitter.allowedReviewers", string.Join(',', reviewers));
        }
    }

    private static IEnumerable<(string Key, string Value)> AgentKeys(BoardSettings boards)
    {
        var pressure = boards.HostPressure ?? new BoardHostPressureSettings();
        (string Key, int? Value)[] numbers =
        [
            ("boards.maxConcurrentAgents", boards.MaxConcurrentAgents),
            ("boards.maxOpenAgents", boards.MaxOpenAgents),
            ("boards.hostPressure.maxSwapOutMiB", pressure.MaxSwapOutMiB),
            ("boards.hostPressure.maxLoadPercent", pressure.MaxLoadPercent),
            ("boards.hostPressure.maxHeavyWaiting", pressure.MaxHeavyWaiting),
        ];
        return numbers.Where(static n => n.Value is not null).Select(static n => (n.Key, n.Value.GetValueOrDefault().ToString(CultureInfo.InvariantCulture)));
    }

    private static IEnumerable<(string Key, string Value)> PrSyncKeys(BoardPrSyncSettings? sync)
    {
        if (sync is null)
        {
            yield break;
        }

        if (sync.Filter is { } filter)
        {
            yield return ("boards.prSync.filter", filter == BoardPrFilter.All ? "all" : "mine");
        }

        if (sync.Authors is { } authors)
        {
            yield return ("boards.prSync.authors", string.Join(',', authors));
        }

        if (sync.StaleHours is { } hours)
        {
            yield return ("boards.prSync.staleHours", hours.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static IEnumerable<(string Key, string Value)> TriageKeys(BoardTriageSettings? triage)
    {
        if (triage is null)
        {
            yield break;
        }

        foreach (var pair in TriageScalarKeys(triage))
        {
            yield return pair;
        }

        foreach (var pair in TriageCollectionKeys(triage))
        {
            yield return pair;
        }
    }

    private static IEnumerable<(string Key, string Value)> TriageScalarKeys(BoardTriageSettings triage)
    {
        if (triage.Enabled is { } enabled)
        {
            yield return ("boards.triage.enabled", enabled ? "true" : "false");
        }

        if (triage.Connection is { } connection)
        {
            yield return ("boards.triage.connection", connection);
        }

        if (triage.Assignee is { } assigneeId)
        {
            yield return ("boards.triage.assigneeId", assigneeId);
        }

        if (triage.BugLabel is { } bugLabelId)
        {
            yield return ("boards.triage.bugLabelId", bugLabelId);
        }

        if (triage.WorkflowSlug is { } workflowSlug)
        {
            yield return ("boards.triage.workflowSlug", workflowSlug);
        }

        if (triage.DefaultRepo is { } defaultRepo)
        {
            yield return ("boards.triage.defaultRepo", defaultRepo);
        }

        if (triage.Board is { } boardId)
        {
            yield return ("boards.triage.boardId", boardId);
        }
    }

    private static IEnumerable<(string Key, string Value)> TriageCollectionKeys(BoardTriageSettings triage)
    {
        if (triage.AllowedStates is { } stateIds)
        {
            yield return ("boards.triage.allowedStateIds", string.Join(',', stateIds));
        }

        if (triage.AllowedStateTypes is { } stateTypes)
        {
            yield return ("boards.triage.allowedStateTypes", string.Join(',', stateTypes));
        }

        if (triage.TeamRepos is { } teamRepos)
        {
            foreach (var (team, repo) in teamRepos.OrderBy(static p => p.Key, StringComparer.Ordinal))
            {
                yield return ($"boards.triage.teamRepos.{team}", repo);
            }
        }
    }
}

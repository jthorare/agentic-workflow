using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Ownership scope helpers (<see cref="ListLinearIssuesService"/>, continued; #5258).</summary>
internal sealed partial class ListLinearIssuesService
{
    private static bool Is(string? value, string expected) => string.Equals(value, expected, StringComparison.Ordinal);

    private static int PriorityRank(LinearIssueRowView issue) => issue.Priority == 0 ? int.MaxValue : issue.Priority;

    private static bool ExcludeMineAssignee(Query q, string viewerId) =>
        (q.Scope is null || Is(q.Scope, ScopeAssigned)) && q.Assignee is not null && !Is(q.Assignee, viewerId);

    private static bool TeamsExcludedAssignee(Query q, LinearPersonView? viewer) =>
        viewer is not null && !Is(q.Scope, ScopeProjects) && Is(q.Assignee, viewer.Id);

    private static Result<string> ParseGroup(string? raw)
    {
        var group = Text(raw) ?? Mine;
        return Is(group, Mine) || Is(group, Teams) ? Results.Success(group) : SindriErrors.InvalidQuery.With($"group is 'mine' or 'teams', not '{group}'");
    }

    private static Result<string?> ParseScope(string? raw)
    {
        var scope = Text(raw);
        return scope is null || Is(scope, ScopeMyWork) || Is(scope, ScopeAssigned) || Is(scope, ScopeProjects)
            ? Results.Success(scope)
            : SindriErrors.InvalidQuery.With($"scope is '{ScopeMyWork}', '{ScopeAssigned}' or '{ScopeProjects}', not '{scope}'");
    }

    private static (string? StateId, IReadOnlyList<string>? StateTypes) ParseState(string? raw)
    {
        var state = Text(raw);
        if (state is null || Is(state, "open"))
        {
            return (null, _open);
        }

        return (Is(state, "all") ? null : state, null);
    }

    private static LinearIssueFactsFilter MineFilter(Query q, string viewerId) =>
        Is(q.Scope, ScopeMyWork)
            ? new LinearIssueFactsFilter(q.Team, q.Assignee, q.StateTypes, q.Project, q.Cycle, ContextPage) { ProjectLead = viewerId, IncludeAssignedToLead = true }
            : Is(q.Scope, ScopeProjects)
                ? new LinearIssueFactsFilter(q.Team, q.Assignee, q.StateTypes, q.Project, q.Cycle, ContextPage) { ProjectLead = viewerId }
                : new LinearIssueFactsFilter(q.Team, viewerId, q.StateTypes, q.Project, q.Cycle, ContextPage);

    private async ValueTask<Result<List<LinearIssueRowView>>> CollectMine(LinearIssueFactsFilter filter, bool scanAll, CancellationToken cancellationToken)
    {
        List<LinearIssueRowView> collected = [];
        LinearIssuePosition? position = null;
        var max = scanAll ? MaxPages : 1;
        for (var pages = 0; pages < max; pages++)
        {
            var page = await facts.Issues(filter, position, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            collected.AddRange(page.Value.Issues);
            if (!page.Value.More || page.Value.Issues.Count == 0)
            {
                break;
            }

            position = Position(page.Value.Issues[^1]);
        }

        return collected;
    }

    // why: Context says which issues are in a led project through the same filter the list pages; reading the projects themselves costs every list read (issue 6429)
    private async ValueTask<Result<HashSet<string>>> LedRecords(Query q, string viewerId, CancellationToken cancellationToken)
    {
        HashSet<string> records = new(StringComparer.Ordinal);
        if (q.Scope is null || Is(q.Scope, ScopeAssigned))
        {
            return records;
        }

        var filter = new LinearIssueFactsFilter(q.Team, q.Assignee, q.StateTypes, q.Project, q.Cycle, ContextPage) { ProjectLead = viewerId };
        var led = await CollectMine(filter, scanAll: true, cancellationToken).ConfigureAwait(false);
        if (led.IsError)
        {
            return led.Error;
        }

        records.UnionWith(led.Value.Select(static i => i.Record));
        return records;
    }

    private static LinearIssueRowView Annotate(LinearIssueRowView issue, string viewerId, HashSet<string> led, string? scope)
    {
        if (scope is null)
        {
            return issue;
        }

        List<string> reasons = [];
        if (!Is(scope, ScopeProjects) && Is(issue.Assignee?.Id, viewerId))
        {
            reasons.Add(ScopeAssigned);
        }

        if (led.Contains(issue.Record))
        {
            reasons.Add("project");
        }

        return issue with { MatchedBy = reasons };
    }

    private static bool InMine(LinearIssueRowView issue, ScopeContext owner, string? scope)
    {
        if (owner.Viewer is null)
        {
            return false;
        }

        var assigned = Is(issue.Assignee?.Id, owner.Viewer.Id);
        var led = owner.Led.Contains(issue.Record);
        return Is(scope, ScopeMyWork) ? assigned || led : Is(scope, ScopeProjects) ? led : assigned;
    }
}

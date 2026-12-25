using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using static Aw.Sindri.Tests.LinearIssues.LinearIssueRows;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>ListLinearIssues ownership scopes (#5258): My work (assigned OR led projects), Assigned to me, Projects I lead, deduplication, match reasons, all states, and teams exclusion.</summary>
[Lane(TestLane.Unit)]
public sealed class ListLinearIssuesMyWorkTests
{
    private const string LedProject = "00000000-0000-4000-8000-0000000000b1";
    private const string OtherProject = "00000000-0000-4000-8000-0000000000b2";

    private readonly FakeLinearIssueFacts _facts = new FakeLinearIssueFacts()
        .WithSource(Connected(Viewer))
        .WithLedProjects(ViewerId, LedProject);

    private readonly FakeLinearItemLinks _links = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ListLinearIssuesService Service() => new(_facts, _links);

    private async Task<ListLinearIssuesResponse> Ask(ListLinearIssuesRequest request)
    {
        var result = await Service().Handle(request, Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        return result.Value;
    }

    private void SeedExample() => _ = _facts.WithIssues(
        Row("ENG-1", Viewer, priority: 1, updatedMinutesAgo: 10),                                // A: assigned outside projects
        Row("ENG-2", Sam, priority: 2, updatedMinutesAgo: 20, projectId: LedProject),            // B: teammate on led project
        Row("ENG-3", assignee: null, priority: 3, updatedMinutesAgo: 30, projectId: LedProject), // C: unassigned on led project
        Row("ENG-4", Viewer, priority: 4, updatedMinutesAgo: 40, projectId: LedProject),         // D: matches both
        Row("ENG-5", Sam, priority: 1, updatedMinutesAgo: 5, projectId: OtherProject));          // E: unrelated

    [Fact]
    public async Task My_work_combines_assigned_and_led_projects_with_or_deduplicates_across_pages_and_explains_each_match()
    {
        SeedExample();
        _ = _facts.WithPageSize(2);

        var first = await Ask(new ListLinearIssuesRequest(Group: "mine", Limit: "2", Scope: "my-work"));
        var second = await Ask(new ListLinearIssuesRequest(Group: "mine", Limit: "2", After: first.Next, Scope: "my-work"));

        Expect.Sequence(["ENG-1", "ENG-2"], [.. first.Rows.Select(static r => r.Key)]);
        Expect.Sequence(["ENG-3", "ENG-4"], [.. second.Rows.Select(static r => r.Key)]);
        Expect.Equal(4, first.Total);
        Assert.Null(second.Next);
        Expect.Sequence(["assigned"], first.Rows[0].MatchedBy!);
        Expect.Sequence(["project"], first.Rows[1].MatchedBy!);
        Expect.Sequence(["project"], second.Rows[0].MatchedBy!);
        Expect.Sequence(["assigned", "project"], second.Rows[1].MatchedBy!);
    }

    [Fact]
    public async Task Assigned_scope_returns_only_issues_assigned_to_viewer()
    {
        SeedExample();

        var response = await Ask(new ListLinearIssuesRequest(Group: "mine", Scope: "assigned"));

        Expect.Sequence(["ENG-1", "ENG-4"], [.. response.Rows.Select(static r => r.Key)]);
        Assert.All(response.Rows, static r => Expect.Sequence(["assigned"], r.MatchedBy!));
    }

    [Fact]
    public async Task Projects_scope_returns_teammate_and_unassigned_issues_in_led_projects_only()
    {
        SeedExample();

        var response = await Ask(new ListLinearIssuesRequest(Group: "mine", Scope: "projects"));

        Expect.Sequence(["ENG-2", "ENG-3", "ENG-4"], [.. response.Rows.Select(static r => r.Key)]);
        Assert.All(response.Rows, static r => Expect.Sequence(["project"], r.MatchedBy!));
    }

    [Fact]
    public async Task My_work_applies_assignee_filter_with_and_and_state_all_includes_closed()
    {
        _ = _facts.WithIssues(
            Row("ENG-1", Viewer, priority: 1),
            Row("ENG-2", Sam, priority: 2, projectId: LedProject),
            Row("ENG-6", Sam, priority: 3, stateType: "completed", projectId: LedProject),
            Row("ENG-7", Viewer, priority: 4, stateType: "canceled"));

        var teammate = await Ask(new ListLinearIssuesRequest(Group: "mine", Assignee: SamId, Scope: "my-work"));
        var allStates = await Ask(new ListLinearIssuesRequest(Group: "mine", State: "all", Scope: "my-work"));

        Expect.Sequence(["ENG-2"], [.. teammate.Rows.Select(static r => r.Key)]);
        Expect.Sequence(["ENG-1", "ENG-2", "ENG-6", "ENG-7"], [.. allStates.Rows.Select(static r => r.Key)]);
    }

    [Fact]
    public async Task Teams_group_excludes_issues_already_shown_by_the_active_scope()
    {
        SeedExample();

        var afterMyWork = await Ask(new ListLinearIssuesRequest(Group: "teams", Scope: "my-work"));
        var afterProjects = await Ask(new ListLinearIssuesRequest(Group: "teams", Scope: "projects"));

        Expect.Sequence(["ENG-5"], [.. afterMyWork.Rows.Select(static r => r.Key)]);
        Expect.Sequence(["ENG-5", "ENG-1"], [.. afterProjects.Rows.Select(static r => r.Key)]);
    }

    [Fact]
    public async Task An_unknown_scope_is_refused_with_invalid_query()
    {
        var result = await Service().Handle(new ListLinearIssuesRequest(Group: "mine", Scope: "nope"), Token);

        Expect.Equal(SindriErrors.InvalidQuery.Code, result.Error.Code);
        Assert.Empty(_facts.Asked);
    }

    [Fact]
    public async Task Without_a_scope_matched_by_is_omitted_to_preserve_the_existing_contract()
    {
        SeedExample();

        var response = await Ask(new ListLinearIssuesRequest(Group: "mine"));

        Assert.All(response.Rows, static r => Assert.Null(r.MatchedBy));
    }
}

using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using static Aw.Sindri.Tests.LinearIssues.LinearIssueRows;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>ListLinearIssues' filters narrow the stored issues before any paging (issue 5257): a match is found however many issues come before it.</summary>
[Lane(TestLane.Unit)]
public sealed class ListLinearIssuesFilterTests
{
    private const string Label = "00000000-0000-4000-8000-0000000000d1";
    private const string State = "00000000-0000-4000-8000-000000000053";
    private const string EngProject = "00000000-0000-4000-8000-0000000000b1";
    private const string OpsProject = "00000000-0000-4000-8000-0000000000b2";
    private const string OtherProject = "00000000-0000-4000-8000-0000000000b3";
    private const string Initiative = "00000000-0000-4000-8000-000000000071";

    private readonly FakeLinearIssueFacts _facts = new FakeLinearIssueFacts().WithSource(Connected(Viewer)).WithInitiative(Initiative, EngProject, OpsProject);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ListLinearIssuesResponse> Ask(ListLinearIssuesRequest request)
    {
        var result = await new ListLinearIssuesService(_facts, new FakeLinearItemLinks()).Handle(request, Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        return result.Value;
    }

    private static string[] Keys(ListLinearIssuesResponse response) => [.. response.Rows.Select(static r => r.Key)];

    private static ListLinearIssuesRequest Request(string group, string filter) => filter switch
    {
        "state" => new ListLinearIssuesRequest(group, State: State),
        "priority" => new ListLinearIssuesRequest(group, Priority: "1"),
        "label" => new ListLinearIssuesRequest(group, Label: Label),
        _ => new ListLinearIssuesRequest(group, Initiative: Initiative),
    };

    // why: the one match is the oldest issue, behind more of the same person's issues than one store read (200) or one scan (50 reads) returns
    private static LinearIssueRowView[] Behind(int others, LinearPersonView assignee) =>
    [
        .. Enumerable.Range(1, others).Select(n => Row("ENG-" + n.ToString(CultureInfo.InvariantCulture), assignee, updatedMinutesAgo: n, projectId: OtherProject)),
        Row("ENG-999", assignee, priority: 1, updatedMinutesAgo: 5000, stateId: State, labelId: Label, projectId: EngProject),
    ];

    [Theory]
    [InlineData("state")]
    [InlineData("priority")]
    [InlineData("label")]
    [InlineData("initiative")]
    public async Task Mine_finds_a_match_behind_200_newer_issues(string filter)
    {
        _ = _facts.WithIssues(Behind(others: 200, Viewer));

        var response = await Ask(Request("mine", filter));

        Expect.Sequence(["ENG-999"], Keys(response));
        Expect.Equal(1, response.Total);
        Assert.Null(response.Next);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("priority")]
    [InlineData("label")]
    [InlineData("initiative")]
    public async Task Teams_finds_a_match_behind_more_issues_than_one_scan_reads(string filter)
    {
        _ = _facts.WithPageSize(1).WithIssues(Behind(others: 60, Sam));

        var response = await Ask(Request("teams", filter));

        Expect.Sequence(["ENG-999"], Keys(response));
        Expect.Equal(1, response.Total);
        Assert.Null(response.Next);
    }

    [Fact]
    public async Task An_initiative_keeps_its_projects_issues_in_every_team()
    {
        _ = _facts.WithIssues(
            Row("ENG-1", Sam, updatedMinutesAgo: 1, projectId: EngProject),
            Row("ENG-2", Sam, updatedMinutesAgo: 2, projectId: OtherProject),
            Row("ENG-3", Sam, updatedMinutesAgo: 3),
            Row("OPS-4", Sam, updatedMinutesAgo: 4, projectId: OpsProject));

        Expect.Sequence(["ENG-1", "OPS-4"], Keys(await Ask(new ListLinearIssuesRequest(Group: "teams", Initiative: Initiative))));
        Expect.Sequence(["OPS-4"], Keys(await Ask(new ListLinearIssuesRequest(Group: "teams", Team: "OPS", Initiative: Initiative))));
    }

    [Fact]
    public async Task Initiative_pages_hold_only_its_issues_and_the_last_one_totals_them()
    {
        _ = _facts.WithIssues(
            Row("ENG-1", Sam, updatedMinutesAgo: 1, projectId: EngProject),
            Row("ENG-2", Sam, updatedMinutesAgo: 2, projectId: OtherProject),
            Row("OPS-3", Sam, updatedMinutesAgo: 3, projectId: OpsProject));

        var first = await Ask(new ListLinearIssuesRequest(Group: "teams", Initiative: Initiative, Limit: "1"));
        var second = await Ask(new ListLinearIssuesRequest(Group: "teams", Initiative: Initiative, Limit: "1", After: first.Next));

        Expect.Sequence(["ENG-1"], Keys(first));
        Expect.Sequence(["OPS-3"], Keys(second));
        Expect.Equal(2, second.Total);
    }

    [Fact]
    public async Task An_initiative_nothing_has_gives_empty_rows_not_an_error()
    {
        _ = _facts.WithIssues(Row("ENG-1", Sam, projectId: EngProject));

        var response = await Ask(new ListLinearIssuesRequest(Group: "teams", Initiative: "00000000-0000-4000-8000-0000000000ff"));

        Assert.Empty(response.Rows);
        Expect.Equal(0, response.Total);
        Assert.Null(response.Next);
    }

    [Fact]
    public async Task A_blank_initiative_is_no_filter()
    {
        _ = _facts.WithIssues(Row("ENG-1", Sam));

        Expect.Sequence(["ENG-1"], Keys(await Ask(new ListLinearIssuesRequest(Group: "teams", Initiative: " "))));
        Assert.Null(Expect.Only(_facts.Asked).Filter.Initiative);
    }
}

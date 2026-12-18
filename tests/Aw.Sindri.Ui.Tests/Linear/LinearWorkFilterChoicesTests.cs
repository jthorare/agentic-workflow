using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>The filter bar's choices on a first open that shows no issue (issue 5257): they come from the connected workspace, not from the rows on screen.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearWorkFilterChoicesTests
{
    // The ids the served goldens carry: the connection's first team, and a state and an active member of that team's lookups.
    private const string Team = "ENG";
    private const string InProgress = "00000000-0000-4000-8000-000000000052";
    private const string SamLee = "00000000-0000-4000-8000-0000000000a2";

    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_first_open_with_no_issues_offers_the_connected_team()
    {
        var work = await ShownEmpty();

        Assert.Contains(Team, Offered(work, "team"), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_first_open_with_no_issues_offers_the_connected_teams_states()
    {
        var work = await ShownEmpty();

        Assert.Contains(InProgress, Offered(work, "state"), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_first_open_with_no_issues_offers_a_member_no_shown_issue_names()
    {
        var work = await ShownEmpty();

        Assert.Contains(SamLee, Offered(work, "assignee"), StringComparer.Ordinal);
    }

    // Linear is connected (the fake's connection names ENG, and ENG's lookups are served), the viewer is known, and both groups come back empty.
    private async Task<LinearWorkViewModel> ShownEmpty()
    {
        _f.Mine = LinearFixture.Nothing("mine");
        _f.Teams = LinearFixture.Nothing("teams");
        var work = await _f.Shown(Token);
        Assert.Equal((false, false, 0, 0), (work.IsLoading, work.ShowsConnect, work.Mine.Rows.Count, work.Teams.Rows.Count));   // the arrangement: an answered, connected, empty list
        return work;
    }

    private static List<string> Offered(LinearWorkViewModel work, string filter) =>
        [.. work.Filter(filter).Choices.Select(static c => c.Value).OfType<string>()];
}

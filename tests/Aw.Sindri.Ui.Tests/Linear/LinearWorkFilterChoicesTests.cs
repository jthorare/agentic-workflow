using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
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

    [Fact]
    public async Task A_team_that_had_not_synced_is_asked_again_and_then_offers_its_states()
    {
        var served = _f.Server.LinearLookupsAnswer;
        _f.Server.LinearLookupsAnswer = NotSynced(served);
        var work = await ShownEmpty();
        Assert.DoesNotContain(InProgress, Offered(work, "state"), StringComparer.Ordinal);
        _f.Server.LinearLookupsAnswer = served;

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Contains(InProgress, Offered(work, "state"), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_failed_connection_read_says_why()
    {
        _f.Server.LinearConnectionAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-LEDGER-001", "ledger unavailable");

        var work = await ShownEmpty();

        Assert.Equal((true, "Couldn't load all filter choices. Ledger unavailable · SND-LEDGER-001"), (work.ShowsChoicesFailed, work.ChoicesFailedText));
    }

    [Fact]
    public async Task Retry_after_a_failed_connection_read_offers_the_team_and_drops_the_line()
    {
        var served = _f.Server.LinearConnectionAnswer;
        _f.Server.LinearConnectionAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-LEDGER-001", "ledger unavailable");
        var work = await ShownEmpty();
        _f.Server.LinearConnectionAnswer = served;

        await work.RetryChoices();

        Assert.Equal((false, true), (work.ShowsChoicesFailed, Offered(work, "team").Contains(Team, StringComparer.Ordinal)));
    }

    [Fact]
    public async Task A_failed_lookups_read_says_why_until_retry_reads_it()
    {
        var served = _f.Server.LinearLookupsAnswer;
        _f.Server.LinearLookupsAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-LEDGER-001", "ledger unavailable");
        var work = await ShownEmpty();
        Assert.True(work.ShowsChoicesFailed);
        _f.Server.LinearLookupsAnswer = served;

        await work.RetryChoices();

        Assert.False(work.ShowsChoicesFailed);
    }

    [Fact]
    public async Task An_error_inside_Sindri_reads_as_a_plain_sentence_with_its_code()
    {
        _f.Server.LinearConnectionAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-API-005", "GET /sindri/linear/connection failed with SqliteException");

        var work = await ShownEmpty();

        Assert.Equal("Couldn't load all filter choices. Sindri hit an error of its own, and Retry may help · SND-API-005", work.ChoicesFailedText);
    }

    [Fact]
    public async Task The_choices_line_hides_while_the_list_reads_line_shows()
    {
        var work = await ShownWithBothFailing();

        Assert.Equal((true, false), (work.ShowsReadProblem, work.ShowsChoicesFailed));
    }

    [Fact]
    public async Task The_list_reads_Retry_reads_the_choices_again()
    {
        var served = _f.Server.LinearConnectionAnswer;
        var work = await ShownWithBothFailing();
        _f.Server.LinearConnectionAnswer = served;
        _f.Mine = LinearFixture.Nothing("mine");

        await work.RetryStrip();

        Assert.Equal((false, false, true), (work.ShowsReadProblem, work.ShowsChoicesFailed, Offered(work, "team").Contains(Team, StringComparer.Ordinal)));
    }

    [Fact]
    public async Task The_choices_line_is_back_when_only_the_choices_still_fail()
    {
        var work = await ShownWithBothFailing();
        _f.Mine = LinearFixture.Nothing("mine");

        await work.RetryStrip();

        Assert.Equal((false, true), (work.ShowsReadProblem, work.ShowsChoicesFailed));
    }

    [Fact]
    public async Task A_team_removed_before_it_synced_takes_its_failed_read_with_it()
    {
        _f.Server.LinearLookupsFor = static team => string.Equals(team, "OPS", StringComparison.Ordinal)
            ? RouteAnswer.Problem(HttpStatusCode.NotFound, "SND-LINEAR-003", "the profile doesn't pick team OPS")
            : null;
        var work = await ShownEmpty();
        Assert.True(work.ShowsChoicesFailed);
        _f.Server.LinearConnectionAnswer = ConnectionOf(Team);

        await work.Refresh(LinearFixture.Url, Token);

        Assert.False(work.ShowsChoicesFailed);
    }

    [Fact]
    public async Task A_connection_that_names_no_team_leaves_no_failed_lookups()
    {
        _f.Server.LinearLookupsAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-LEDGER-001", "ledger unavailable");
        var work = await ShownEmpty();
        Assert.True(work.ShowsChoicesFailed);
        _f.Server.LinearConnectionAnswer = ConnectionOf();

        await work.Refresh(LinearFixture.Url, Token);

        Assert.False(work.ShowsChoicesFailed);
    }

    [Fact]
    public async Task A_read_that_is_cancelled_leaves_the_later_teams_to_be_asked()
    {
        _f.Mine = LinearFixture.Nothing("mine");
        _f.Teams = LinearFixture.Nothing("teams");
        var held = _f.Server.LinearLookupsGate = new TaskCompletionSource();
        using var left = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var work = _f.Work();
        work.Choose(linear: true);
        work.SetShown(shown: true);
        var read = work.Refresh(LinearFixture.Url, left.Token);
        await left.CancelAsync();
        _ = await Record.ExceptionAsync(() => read);
        Assert.DoesNotContain("OPS", _f.Server.LinearLookupsRead, StringComparer.Ordinal);   // the arrangement: the read ended on the first team
        _f.Server.LinearLookupsGate = null;
        held.SetResult();

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Contains("OPS", _f.Server.LinearLookupsRead, StringComparer.Ordinal);
    }

    // The served connection with only these of its teams.
    private RouteAnswer ConnectionOf(params string[] keys)
    {
        var connection = JsonNode.Parse(_f.Server.LinearConnectionAnswer.Body)!; // why: the golden is a JSON document
        var teams = connection["teams"]!.AsArray(); // why: the connection always carries its teams
        connection["teams"] = new JsonArray([.. teams.Where(t => keys.Contains((string?)t!["key"], StringComparer.Ordinal)).Select(static t => t!.DeepClone())]); // why: a team is an object with a key
        return LinearFixture.Served(connection);
    }

    // A good first list with a failed connection read, then a list read that fails too.
    private async Task<LinearWorkViewModel> ShownWithBothFailing()
    {
        _f.Server.LinearConnectionAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-LEDGER-001", "ledger unavailable");
        var work = await ShownEmpty();
        _f.Mine = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-LEDGER-001", "ledger unavailable");
        await work.Refresh(LinearFixture.Url, Token);
        return work;
    }

    // The served lookups as they are before the first sync: no time and empty lists.
    private static RouteAnswer NotSynced(RouteAnswer served)
    {
        var lookups = JsonNode.Parse(served.Body)!; // why: the golden is a JSON document
        lookups["syncedAt"] = null;
        foreach (var list in new[] { "states", "members", "labels", "cycles" })
        {
            lookups[list] = new JsonArray();
        }

        return LinearFixture.Served(lookups);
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

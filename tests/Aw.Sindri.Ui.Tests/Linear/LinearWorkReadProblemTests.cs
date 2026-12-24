using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>The line and the action of each failed list read on the Work page's Linear view (#5259): which words each kind of failure gets, and that Retry reads again.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearWorkReadProblemTests
{
    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void ListAnswers(RouteAnswer answer) => (_f.Mine, _f.Teams) = (answer, answer);

    // The "mine" page with another page after it, so "Show more" asks Sindri.
    private void Paged()
    {
        var first = LinearFixture.Golden("mine");
        (first["next"], first["total"]) = ("cursor-1", 60);
        _f.Mine = LinearFixture.Served(first);
    }

    private static RouteAnswer Refusal(string code, string detail) => RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, code, detail);

    [Fact]
    public async Task Nothing_answering_is_the_one_failure_worded_as_Sindri_is_not_answering()
    {
        _f.Server.GoDown();

        var work = await _f.Shown(Token);

        Assert.Equal((LinearReadProblem.Unreachable, true, "Sindri isn't answering"), (work.ReadProblem, work.ShowsReadProblem, work.ReadProblemText));
    }

    [Fact]
    public async Task An_error_of_Sindris_own_is_said_in_plain_words_with_its_code_on_the_list_line_and_on_the_card()
    {
        var failed = Refusal("SND-API-005", "GET /sindri/linear/issues failed with SqliteException; the control plane logged it");
        ListAnswers(failed);
        _f.Server.LinearSinceAnswer = failed;

        var work = await _f.Shown(Token);

        const string Reason = "Sindri hit an error of its own, and Retry may help · SND-API-005";
        Assert.Equal(("Couldn't load your issues. " + Reason, "Couldn't load what changed", Reason), (work.ReadProblemText, work.StripReason, work.StripDetail));
    }

    [Fact]
    public async Task A_call_past_its_deadline_says_it_took_too_long_not_that_Sindri_is_not_answering()
    {
        var late = Refusal("SND-UI-002", SindriUiErrors.DeadlineMessage("127.0.0.1:7410", SindriApiClient.CallTimeout.TotalSeconds));
        ListAnswers(late);
        _f.Server.LinearSinceAnswer = late;

        var work = await _f.Shown(Token);

        const string Reason = "Sindri took too long to answer · SND-UI-002";
        Assert.Equal((false, "Couldn't load your issues. " + Reason, Reason), (work.IsSindriDown, work.ReadProblemText, work.StripDetail));
    }

    [Fact]
    public async Task A_failed_first_read_shows_no_count_because_none_is_known()
    {
        ListAnswers(Refusal("SND-LEDGER-002", "the ledger is busy"));

        var work = await _f.Shown(Token);

        Assert.Equal((string.Empty, "Couldn't load your issues"), (work.Mine.Count, work.Mine.Empty));
    }

    [Fact]
    public async Task Filters_with_no_match_are_not_said_beside_a_failed_read()
    {
        var work = await _f.Shown(Token);
        ListAnswers(LinearFixture.Nothing("mine"));
        work.Filter("team").Pick("ENG");
        await work.Reading;
        Assert.True(work.ShowsNoMatch);
        ListAnswers(Refusal("SND-LEDGER-002", "the ledger is busy"));

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal((false, "Couldn't load your issues"), (work.ShowsNoMatch, work.Mine.Empty));
    }

    [Theory]
    [InlineData(true)]    // no team issue either
    [InlineData(false)]   // the team rows stay beside the empty "Assigned to you"
    public async Task After_a_failed_read_an_empty_list_does_not_still_say_that_none_is_assigned(bool noTeamIssue)
    {
        _f.Mine = LinearFixture.Nothing("mine");
        _f.Teams = noTeamIssue ? LinearFixture.Nothing("teams") : _f.Teams;
        var work = await _f.Shown(Token);
        Assert.Equal("No open issues assigned to you", work.Mine.Empty);
        var teamRows = work.Teams.Rows.Count;
        ListAnswers(Refusal("SND-LEDGER-002", "the ledger is busy"));

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal(("Couldn't load your issues", string.Empty, teamRows), (work.Mine.Empty, work.Mine.Count, work.Teams.Rows.Count));
    }

    [Fact]
    public async Task A_failed_Show_more_keeps_the_true_none_assigned_line_of_the_good_read_above_it()
    {
        _f.Mine = LinearFixture.Nothing("mine");
        var teams = LinearFixture.Golden("teams-page2");
        (teams["next"], teams["total"]) = ("cursor-1", 60);
        _f.Teams = LinearFixture.Served(teams);
        var work = await _f.Shown(Token);
        ListAnswers(Refusal("SND-LEDGER-002", "the ledger is busy"));

        await work.ShowMore();

        Assert.Equal((true, "No open issues assigned to you"), (work.ShowsReadProblem, work.Mine.Empty));
    }

    [Fact]
    public async Task A_Show_more_that_works_after_a_failed_one_takes_the_line_away()
    {
        Paged();
        var work = await _f.Shown(Token);
        Assert.True(work.HasMore);
        var (mine, teams) = (_f.Mine, _f.Teams);
        ListAnswers(Refusal("SND-LEDGER-002", "the ledger is busy"));
        await work.ShowMore();
        Assert.True(work.ShowsReadProblem);
        (_f.Mine, _f.Teams) = (mine, teams);

        await work.ShowMore();

        Assert.Equal((LinearReadProblem.None, false, string.Empty, string.Empty), (work.ReadProblem, work.ShowsReadProblem, work.ReadProblemText, work.AsOfText));
    }

    [Fact]
    public async Task A_Show_more_that_works_leaves_the_line_of_a_failed_full_read_because_the_rows_above_are_still_old()
    {
        Paged();
        var work = await _f.Shown(Token);
        var (mine, teams) = (_f.Mine, _f.Teams);
        ListAnswers(Refusal("SND-LEDGER-002", "the ledger is busy"));
        await work.Refresh(LinearFixture.Url, Token);
        await work.ShowMore();   // fails too: the full read's failure still stands
        (_f.Mine, _f.Teams) = (mine, teams);

        await work.ShowMore();

        Assert.True(work.ShowsReadProblem);
    }

    [Fact]
    public async Task A_late_failure_of_an_older_read_does_not_put_the_line_back()
    {
        var work = await _f.Shown(Token);
        var (mine, teams) = (_f.Mine, _f.Teams);
        ListAnswers(Refusal("SND-LEDGER-002", "the ledger is busy"));
        var gate = _f.Server.LinearIssuesGate = new TaskCompletionSource();
        var older = work.Refresh(LinearFixture.Url, Token);
        _f.Server.LinearIssuesGate = null;
        (_f.Mine, _f.Teams) = (mine, teams);
        await work.Refresh(LinearFixture.Url, Token);

        gate.SetResult();
        await older;

        Assert.Equal((false, string.Empty), (work.ShowsReadProblem, work.ReadProblemText));
    }

    [Fact]
    public async Task Any_other_refusal_shows_its_own_reason_and_code()
    {
        ListAnswers(Refusal("SND-LEDGER-002", "the ledger is busy"));

        var work = await _f.Shown(Token);

        Assert.Equal((LinearReadProblem.Refused, false, "Couldn't load your issues. The ledger is busy · SND-LEDGER-002"), (work.ReadProblem, work.IsSindriDown, work.ReadProblemText));
    }

    [Fact]
    public async Task An_older_Sindri_keeps_its_own_line_and_shows_no_second_one()
    {
        ListAnswers(new RouteAnswer(HttpStatusCode.NotFound, string.Empty));

        var work = await _f.Shown(Token);

        Assert.Equal((LinearReadProblem.Older, false, string.Empty, string.Empty), (work.ReadProblem, work.ShowsReadProblem, work.ReadProblemText, work.Mine.Empty));
    }

    [Fact]
    public async Task Retry_reads_the_list_again_and_a_good_answer_clears_the_line()
    {
        ListAnswers(Refusal("SND-VIEW-001", "views stalled at event 100"));
        var work = await _f.Shown(Token);
        var asked = _f.Server.LinearQueries.Count;
        _f.Mine = RouteAnswer.Api("linear-issues", "mine");
        _f.Teams = RouteAnswer.Api("linear-issues", "teams-page2");

        await work.RetryStrip();

        Assert.Equal((asked + 2, LinearReadProblem.None, false, string.Empty, 3), (_f.Server.LinearQueries.Count, work.ReadProblem, work.ShowsReadProblem, work.ReadProblemText, work.Mine.Rows.Count));
    }

    [Theory]
    [InlineData("SND-UI-001", true)]
    [InlineData("SND-UI-002", true)]
    [InlineData("SND-UI-003", false)]
    [InlineData("SND-VIEW-001", false)]
    [InlineData("SND-CONTEXT-002", false)]
    public void Only_the_two_codes_of_a_Sindri_that_did_not_answer_count_as_not_answering(string code, bool expected)
    {
        var error = new Error(code, ErrorKind.Unavailable, "a failure");

        Assert.Equal(expected, SindriApiReads.IsNotAnswering(error));
    }
}

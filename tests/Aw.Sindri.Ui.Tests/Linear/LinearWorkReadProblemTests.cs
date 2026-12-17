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

    private static RouteAnswer Refusal(string code, string detail) => RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, code, detail);

    [Fact]
    public async Task Nothing_answering_is_the_one_failure_worded_as_Sindri_is_not_answering()
    {
        _f.Server.GoDown();

        var work = await _f.Shown(Token);

        Assert.Equal((LinearReadProblem.Unreachable, true, "Sindri isn't answering"), (work.ReadProblem, work.ShowsReadProblem, work.ReadProblemText));
    }

    [Fact]
    public async Task Stalled_views_say_so_with_the_code()
    {
        ListAnswers(Refusal("SND-VIEW-001", "views stalled at event 100"));

        var work = await _f.Shown(Token);

        Assert.Equal((LinearReadProblem.ViewsStalled, true, "Sindri's views are stalled, so this list can't update (SND-VIEW-001)"), (work.ReadProblem, work.ShowsReadProblem, work.ReadProblemText));
    }

    [Theory]
    [InlineData("SND-API-010")]
    [InlineData("SND-API-011")]
    public async Task Views_that_rebuild_or_are_behind_say_so_with_the_code(string code)
    {
        ListAnswers(Refusal(code, "views are rebuilding"));

        var work = await _f.Shown(Token);

        Assert.Equal((LinearReadProblem.ViewsRebuilding, $"Sindri is rebuilding its views, so this list can't update yet ({code})"), (work.ReadProblem, work.ReadProblemText));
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

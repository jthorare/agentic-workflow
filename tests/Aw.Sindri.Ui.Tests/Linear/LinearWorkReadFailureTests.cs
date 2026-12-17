using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// A failed read of the Work page's Linear view says what failed (#5259). On 2026-12-16 the page said "Nothing new since you last looked" and
/// "Sindri isn't answering" over a blank list, while Sindri answered the CLI and the banner said the views were stalled. A refusal that carries one of
/// Sindri's own codes comes from a Sindri that answers, so it is never "isn't answering"; the card says no all-clear beside a failed read; a first read that
/// fails leaves a line where the rows go; the last good rows, their time and the filters stay. Nothing answering at all, and a real empty answer, keep their words.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearWorkReadFailureTests
{
    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A 503 as the API writes one: the title is Sindri's code. A fixture event number, not a real one.
    private static RouteAnswer Refusal(string code) =>
        RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, code, "views stalled at event 100 (item.linked); fix: sindri views rebuild");

    private void ListAnswers(RouteAnswer answer) => (_f.Mine, _f.Teams) = (answer, answer);

    private void NothingChanged() => _f.Server.LinearSinceAnswer = RouteAnswer.Api("linear-since", "empty");

    [Theory]
    [InlineData("SND-VIEW-001")]   // the projector stalled on an event
    [InlineData("SND-API-010")]    // the views rebuild
    [InlineData("SND-API-011")]    // the views are behind the sequence asked for
    public async Task A_refusal_about_the_views_comes_from_a_Sindri_that_answers_so_the_page_does_not_say_it_is_not_answering(string code)
    {
        ListAnswers(Refusal(code));

        var work = await _f.Shown(Token);

        Assert.Equal((false, false), (work.IsSindriDown, work.IsLoading));
    }

    [Fact]
    public async Task After_a_good_read_a_refusal_about_the_views_keeps_the_rows_and_their_time_and_does_not_say_Sindri_is_not_answering()
    {
        var work = await _f.Shown(Token);
        _f.Clock.Advance(TimeSpan.FromMinutes(7));
        ListAnswers(Refusal("SND-VIEW-001"));

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal((false, "as of 00:00", 3), (work.IsSindriDown, work.AsOfText, work.Mine.Rows.Count));
    }

    [Fact]
    public async Task The_card_does_not_say_nothing_is_new_while_the_list_read_beside_it_failed()
    {
        NothingChanged();
        ListAnswers(Refusal("SND-VIEW-001"));

        var work = await _f.Shown(Token);

        Assert.False(work.ShowsNothingNew);
    }

    [Fact]
    public async Task A_first_list_read_that_is_refused_leaves_a_line_where_the_rows_go_not_a_blank_list()
    {
        ListAnswers(Refusal("SND-VIEW-001"));

        var work = await _f.Shown(Token);

        Assert.False(work.IsLoading);
        Assert.NotEqual(string.Empty, work.Mine.Empty, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_first_list_read_that_nothing_answers_leaves_a_line_where_the_rows_go_not_a_blank_list()
    {
        _f.Server.GoDown();

        var work = await _f.Shown(Token);

        Assert.True(work.IsSindriDown);
        Assert.NotEqual(string.Empty, work.Mine.Empty, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_filters_stay_through_a_refused_read_and_the_next_read_asks_with_them()
    {
        var work = await _f.Shown(Token);
        work.Filter("team").Pick("ENG");
        await work.Reading;
        ListAnswers(Refusal("SND-VIEW-001"));
        await work.Refresh(LinearFixture.Url, Token);
        ListAnswers(RouteAnswer.Api("linear-issues", "mine"));

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal(("ENG", "ENG", 3), (work.Filter("team").Value, _f.Server.LinearQueries[^1].Team, work.Mine.Rows.Count));
    }

    [Fact]
    public async Task A_read_that_works_again_after_a_refused_first_read_shows_the_rows_and_drops_the_line()
    {
        ListAnswers(Refusal("SND-VIEW-001"));
        var work = await _f.Shown(Token);
        _f.Mine = RouteAnswer.Api("linear-issues", "mine");
        _f.Teams = RouteAnswer.Api("linear-issues", "teams-page2");

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal((false, string.Empty, 3, string.Empty), (work.IsSindriDown, work.AsOfText, work.Mine.Rows.Count, work.Mine.Empty));
    }

    [Fact]
    public async Task When_nothing_answers_at_all_the_page_still_says_Sindri_is_not_answering_and_gives_no_all_clear()
    {
        NothingChanged();
        var work = await _f.Shown(Token);
        Assert.True(work.ShowsNothingNew);
        _f.Server.GoDown();

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal((true, false, true), (work.IsSindriDown, work.ShowsNothingNew, work.StripFailed));
    }

    [Fact]
    public async Task A_changes_read_that_is_refused_after_an_all_clear_takes_the_all_clear_away_and_offers_Retry()
    {
        NothingChanged();
        var work = await _f.Shown(Token);
        _f.Server.LinearSinceAnswer = Refusal("SND-VIEW-001");

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal((false, true, true, false), (work.ShowsNothingNew, work.StripFailed, work.ShowsStrip, work.StripNeedsReconnect));
    }

    [Fact]
    public async Task An_answer_with_no_issue_and_no_change_is_a_real_empty_page_with_the_all_clear()
    {
        NothingChanged();
        _f.Mine = LinearFixture.Nothing("mine");
        _f.Teams = LinearFixture.Nothing("teams");

        var work = await _f.Shown(Token);

        Assert.Equal((false, true, "No open issues assigned to you"), (work.IsSindriDown, work.ShowsNothingNew, work.Mine.Empty));
    }
}

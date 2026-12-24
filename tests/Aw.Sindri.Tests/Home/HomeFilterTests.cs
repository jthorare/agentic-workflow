using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeReads;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Home;

/// <summary>The Home read's filters, source health and card link (issue 5250): pure rules of Core.</summary>
[Lane(TestLane.Unit)]
public sealed class HomeFilterTests
{
    private static HomeRow Row(string id, string? repo, string? project, HomeUrgency? urgency, int blocks = 0)
    {
        var row = HomeRowSamples.Row(id) with { Repo = repo is null ? null : RepoName.From(repo), Rank = new HomeRank(blocks, 5, 0, 0) };
        return urgency is { } level ? row with { Decision = new HomeDecision("k:" + id, "d", HomeDecisionFacts.None, [], [], level, "Answer", project) } : row;
    }

    [Fact]
    public void A_page_keeps_only_the_rows_of_the_filter_and_its_counts_stay_those_of_the_whole_view()
    {
        HomeRow[] rows = [Row("a:1", "demo", "prj_1", HomeUrgency.Blocking), Row("a:2", "demo", "prj_2", HomeUrgency.Waiting), Row("a:3", "other", "prj_1", HomeUrgency.Blocking), Row("a:4", repo: null, project: null, urgency: null)];
        HomeState[] open = [HomeState.Open];

        string[] Ids(HomeFilter filter) => [.. HomePaging.Page(rows, new HomeQuery(Group: null, open, After: null, Limit: 0, Scope: null, filter)).Rows.Select(static r => r.Id.Value)];

        Assert.Equal(["a:1", "a:2"], Ids(new HomeFilter(Repo: RepoName.From("demo"))));
        Assert.Equal(["a:1", "a:3"], Ids(new HomeFilter(Project: "prj_1")));
        Assert.Equal(["a:1", "a:3"], Ids(new HomeFilter(Urgency: HomeUrgency.Blocking)));
        Assert.Equal(["a:1"], Ids(new HomeFilter("prj_1", RepoName.From("demo"), HomeUrgency.Blocking)));
        Assert.Equal(4, HomePaging.Page(rows, new HomeQuery(Group: null, open, After: null, Limit: 0, Scope: null, new HomeFilter(Project: "prj_2"))).Counts.NeedsYou);
    }

    [Fact]
    public void A_filter_never_shows_a_session_another_repos_row()
    {
        HomeRow[] rows = [Row("a:1", "demo", "prj_1", HomeUrgency.Blocking), Row("a:3", "other", "prj_1", HomeUrgency.Blocking)];

        var page = HomePaging.Page(rows, new HomeQuery(Group: null, [HomeState.Open], After: null, Limit: 0, new HomeScope(RepoName.From("demo")), new HomeFilter(Project: "prj_1")));

        Assert.Equal("a:1", Assert.Single(page.Rows).Id.Value);
    }

    [Fact]
    public void A_session_gets_no_decision_of_a_row_with_no_repo()
    {
        var row = Row("a:1", repo: null, "prj_1", HomeUrgency.Blocking) with { Kind = HomeKind.Dm };

        Assert.Null(HomeSessionCut.For(A.Caller().Session().Build(), row).Decision);
        Assert.NotNull(HomeSessionCut.For(A.Caller().Human().Build(), row).Decision);
    }

    [Fact]
    public void A_row_without_a_decision_is_blocking_when_something_waits_behind_it_and_waiting_when_not()
    {
        Assert.Equal(HomeUrgency.Blocking, HomeFilter.UrgencyOf(Row("a:1", repo: null, project: null, urgency: null, blocks: 2)));
        Assert.Equal(HomeUrgency.Waiting, HomeFilter.UrgencyOf(Row("a:2", repo: null, project: null, urgency: null)));
        Assert.Equal(HomeUrgency.Later, HomeFilter.UrgencyOf(Row("a:3", repo: null, project: null, HomeUrgency.Later, blocks: 2)));
        Assert.True(new HomeFilter().IsEmpty);
    }

    [Fact]
    public void A_source_is_unavailable_until_read_ok_after_a_good_read_stale_after_five_minutes_and_keeps_its_last_good_read_through_a_failure()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(HomeRowSamples.Since);
        var board = new HomeSourceBoard(clock);
        board.Expect("aw-meta-owner");

        Assert.Equal(HomeSourceState.Unavailable, board.Current()[0].State);
        Assert.Null(board.Current()[0].LastGoodRead);

        board.Record(new HomeSourceRead("aw-meta-owner", Ok: true));
        Assert.Equal(new HomeSourceHealth("aw-meta-owner", HomeSourceState.Ok, HomeRowSamples.Since), board.Current()[0]);

        clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(HomeSourceState.Stale, board.Current()[0].State);

        board.Record(new HomeSourceRead("aw-meta-owner", Ok: false, "aw-meta exited 2"));
        Assert.Equal(new HomeSourceHealth("aw-meta-owner", HomeSourceState.Unavailable, HomeRowSamples.Since, "aw-meta exited 2"), board.Current()[0]);

        board.Record(new HomeSourceRead("aw-meta-owner", Ok: false, "no aw-meta") { NotSetUp = true });
        Assert.Equal(new HomeSourceHealth("aw-meta-owner", HomeSourceState.NotSetUp, HomeRowSamples.Since, "no aw-meta"), board.Current()[0]);
    }

    [Fact]
    public void A_served_row_is_the_stored_row_member_for_member_plus_its_urgency()
    {
        var row = Row("a:1", "demo", "prj_1", HomeUrgency.Later, blocks: 2) with { SnoozeUntil = HomeRowSamples.Since.AddDays(1), DoneAt = HomeRowSamples.Since };

        var served = HomeServedRow.Of(row);

        // why: Channel has a default, so it stays the last parameter of the served row and Urgency sits before it
        Assert.Equal([.. typeof(HomeRow).GetProperties().Select(static p => p.Name).Where(static n => n != nameof(HomeRow.Channel)), nameof(HomeServedRow.Urgency), nameof(HomeServedRow.Channel)], typeof(HomeServedRow).GetProperties().Select(static p => p.Name), StringComparer.Ordinal);
        Assert.All(typeof(HomeRow).GetProperties(), p => Assert.Equal(p.GetValue(row), typeof(HomeServedRow).GetProperty(p.Name)!.GetValue(served)));
        Assert.Equal(HomeUrgency.Later, served.Urgency);
        Assert.Equal(HomeUrgency.Blocking, HomeServedRow.Of(row with { Decision = null }).Urgency);
    }

    [Fact]
    public void A_card_is_linked_only_on_one_stored_fact_and_never_when_two_cards_claim_it()
    {
        HomeCardFact[] cards = [new("crd-1", "a/b#1", "ENG-1"), new("crd-2", "a/b#2", "ENG-2"), new("crd-3", "a/b#2", IssueKey: null), new("crd-2", PrimaryPr: null, IssueKey: null, "ses-9")];

        Assert.Equal("card:crd-1", HomeCardLink.Resolve(new HomeCardHint(PrimaryPr: "A/B#1"), cards)?.Value);
        Assert.Equal("card:crd-2", HomeCardLink.Resolve(new HomeCardHint(PrimaryPr: "a/b#1", Session: "ses-9"), cards)?.Value);   // the session's own link wins
        Assert.Equal("card:crd-2", HomeCardLink.Resolve(new HomeCardHint(IssueKey: "ENG-2"), cards)?.Value);
        Assert.Null(HomeCardLink.Resolve(new HomeCardHint(PrimaryPr: "a/b#2"), cards));   // two cards bound to one PR: a conflict the board shows, no guess here
        Assert.Null(HomeCardLink.Resolve(new HomeCardHint(PrimaryPr: "a/b#9"), cards));
        Assert.Null(HomeCardLink.Resolve(hint: null, cards));
    }
}

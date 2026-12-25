using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Home;

/// <summary>
/// One Needs You queue (issue 5250): the same decision from three surfaces is one row, one answer takes it off Home for all of them, an unchanged replay does not
/// bring it back and a materially changed fact does. A surface that only goes quiet leaves the row, a source that can't be read clears nothing, and two blockers on
/// one pull request stay two rows.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class HomeDecisionReconcileTests
{
    private const string Reviews = "reviews";
    private const string Boards = "boards";
    private const string Meta = "aw-meta";

    private static readonly DateTimeOffset _now = HomeRowSamples.Since.AddHours(1);
    private static readonly string _review = HomeDecisionIdentity.PullRequest("jthorare/agentic-workflow", 3120, "review-requested");
    private static readonly string _ci = HomeDecisionIdentity.PullRequest("jthorare/agentic-workflow", 3120, "ci-failing");

    private IReadOnlyList<HomeRow> _held = [];

    private static HomeSighting See(string key, string source, string? head = "abc123", bool answered = false, string title = "Review requested: the Home inbox spec") =>
        new(key, new HomeSurface(source, source + "-ref"), HomeRowSamples.Row($"{source}:x") with { Title = title }, new HomeDecisionFacts(Head: head), HomeUrgency.Waiting, "Review the PR", Answered: answered);

    // The same decision from a surface that knows which profile repo it is about.
    private static HomeSighting InRepo(string source, string repo)
    {
        var seen = See(_review, source);
        return seen with { Row = seen.Row with { Repo = RepoName.From(repo) } };
    }

    // Reviews says it is answered; the other two still show the old state.
    private static HomeSighting[] AnsweredOnReviews() => [See(_review, Reviews, answered: true), See(_review, Boards), See(_review, Meta)];

    private static HomeSighting[] ThreeSurfaces(string? head = "abc123") => [See(_review, Reviews, head), See(_review, Boards, head), See(_review, Meta, head)];

    private HomePlan Pass(IReadOnlyList<HomeSighting> sightings, params HomeSourceRead[] reads)
    {
        var plan = HomeDecisionReconcile.Plan(sightings, reads, _held, _now);
        _held = HomePlanFold.Apply(_held, plan);
        return plan;
    }

    private HomeRow[] Open() => [.. _held.Where(static r => r.State == HomeState.Open)];

    [Fact]
    public void The_same_blocker_from_three_surfaces_is_one_row_that_lists_all_three()
    {
        var plan = Pass(ThreeSurfaces());

        var row = Assert.Single(plan.Raised).Row;
        Assert.Equal("need:" + _review, row.Id.Value);
        Assert.Equal(1, row.Version);
        Assert.Equal(HomeDecisionReconcile.SourceName, row.Source.Name);
        Assert.Equal([Meta, Boards, Reviews], [.. row.Decision!.Surfaces.Select(static s => s.Source)]);
        Assert.Equal((HomeUrgency.Waiting, "Review the PR"), (row.Decision.Urgency, row.Decision.NextAction));
        Assert.True(Pass(ThreeSurfaces()).IsEmpty);
    }

    [Fact]
    public void One_answer_takes_it_off_Home_for_every_surface_and_an_unchanged_replay_does_not_reopen_it()
    {
        _ = Pass(ThreeSurfaces());

        var answered = Pass(AnsweredOnReviews());

        Assert.Equal("need:" + _review, Assert.Single(answered.Settled).Id.Value);
        Assert.Empty(Open());
        Assert.Equal(Reviews, Assert.Single(_held).Decision!.AnsweredOn);

        Assert.True(Pass([See(_review, Boards), See(_review, Meta)]).IsEmpty);
        var replay = Pass(ThreeSurfaces());   // the same blocker replayed from all three, nothing changed

        Assert.Empty(replay.Reopened);
        Assert.Empty(replay.Raised);
        Assert.Empty(Open());
    }

    [Fact]
    public void A_surface_that_goes_quiet_leaves_the_row_and_the_row_stays_for_the_others()
    {
        _ = Pass(ThreeSurfaces());

        var plan = Pass([See(_review, Boards), See(_review, Meta)]);

        Assert.Empty(plan.Settled);
        Assert.Empty(plan.Cleared);
        var row = Assert.Single(Open());
        Assert.Equal([Meta, Boards], [.. row.Decision!.Surfaces.Select(static s => s.Source)]);
        Assert.Null(row.Decision.AnsweredOn);

        _ = Pass(ThreeSurfaces());   // it shows there again while the row is open: it just joins

        Assert.Equal(3, Assert.Single(Open()).Decision!.Surfaces.Count);
    }

    [Fact]
    public void An_answer_closes_the_row_for_a_surface_that_still_shows_the_old_state_and_it_stays_closed_on_replay()
    {
        _ = Pass([See(_review, Reviews), See(_review, Boards)]);

        _ = Pass([See(_review, Reviews, answered: true), See(_review, Boards)]);

        Assert.Empty(Open());
        Assert.True(Pass([See(_review, Reviews, answered: true), See(_review, Boards)]).IsEmpty);
        Assert.True(Pass([See(_review, Boards)]).IsEmpty);
        Assert.True(Pass([]).IsEmpty);   // every surface is gone: the answer is still remembered
        Assert.True(Pass([See(_review, Boards)]).IsEmpty);
        Assert.Empty(Open());
    }

    [Fact]
    public void A_surface_that_lags_behind_the_answered_head_does_not_reopen_it_and_a_newer_head_does()
    {
        _ = Pass([See(_review, Reviews), See(_review, Boards)]);

        _ = Pass([See(_review, Reviews, head: "def456", answered: true), See(_review, Boards)]);   // answered at the new head, the board still shows the old one

        Assert.Equal("def456", Assert.Single(_held).Decision!.Facts.Head);
        Assert.Empty(Pass([See(_review, Boards)]).Reopened);
        Assert.Empty(Pass([See(_review, Boards, head: "def456")]).Reopened);
        Assert.Empty(Open());

        _ = Pass([See(_review, Boards, head: "fff999")]);

        _ = Assert.Single(Open());
    }

    [Fact]
    public void An_answer_to_an_older_head_does_not_close_the_new_ask()
    {
        _ = Pass([See(_review, Reviews), See(_review, Boards)]);

        _ = Pass([See(_review, Reviews, answered: true), See(_review, Boards, head: "def456")]);

        var row = Assert.Single(Open());
        Assert.Equal("def456", row.Decision!.Facts.Head);
        Assert.Equal(Boards, Assert.Single(row.Decision.Surfaces).Source);
    }

    [Fact]
    public void A_head_that_returns_to_an_earlier_commit_leaves_the_answered_row_closed()
    {
        _ = Pass([See(_review, Reviews, head: "abc123")]);
        _ = Pass([See(_review, Reviews, head: "def456")]);
        _ = Pass([See(_review, Reviews, head: "def456", answered: true)]);

        var plan = Pass([See(_review, Reviews, head: "abc123")]);   // a force-push back to the first commit: on purpose not a new ask, Home had that commit before

        Assert.Empty(plan.Reopened);
        Assert.Empty(Open());
    }

    [Fact]
    public void An_empty_repo_is_filled_in_by_a_later_surface_and_a_set_one_never_changes()
    {
        _ = Pass([See(_review, Meta)]);
        Assert.Null(Assert.Single(Open()).Repo);

        var filled = Pass([See(_review, Meta), InRepo(Reviews, "demo")]);

        _ = Assert.Single(filled.Changed);
        Assert.Equal("demo", Assert.Single(Open()).Repo?.Value);

        _ = Pass([InRepo(Boards, "other"), See(_review, Meta)]);

        Assert.Equal("demo", Assert.Single(Open()).Repo?.Value);
        Assert.True(Pass([InRepo(Boards, "other"), See(_review, Meta)]).IsEmpty);
    }

    [Fact]
    public void A_fact_learned_after_the_answer_is_not_a_change()
    {
        _ = Pass([See(_review, Reviews, head: null)]);
        _ = Pass([See(_review, Reviews, head: null, answered: true)]);

        Assert.Empty(Pass([See(_review, Boards)]).Reopened);
        Assert.Empty(Open());
    }

    [Fact]
    public void A_pass_that_ended_between_its_events_is_finished_by_the_next_one()
    {
        _ = Pass(ThreeSurfaces());
        var answer = HomeDecisionReconcile.Plan(AnsweredOnReviews(), [], _held, _now);
        _held = HomePlanFold.Apply(_held, answer with { Settled = [] });   // the change was written, the done was not

        _ = Pass([See(_review, Boards), See(_review, Meta)]);

        Assert.Equal(HomeState.Done, Assert.Single(_held).State);
        Assert.Equal(Reviews, _held[0].Decision!.AnsweredOn);

        var moved = HomeDecisionReconcile.Plan(ThreeSurfaces(head: "def456"), [], _held, _now);
        _held = HomePlanFold.Apply(_held, moved with { Changed = [] });   // the revive was written, the change was not

        _ = Pass(ThreeSurfaces(head: "def456"));

        var row = Assert.Single(Open());
        Assert.Equal("def456", row.Decision!.Facts.Head);
        Assert.Null(row.Decision.AnsweredOn);
        Assert.True(Pass(ThreeSurfaces(head: "def456")).IsEmpty);
    }

    [Fact]
    public void An_answered_row_no_surface_asks_for_is_forgotten_after_the_keep_time()
    {
        _ = Pass(ThreeSurfaces());
        _ = Pass(AnsweredOnReviews());

        Assert.True(HomeDecisionReconcile.Plan([], [], _held, _now + HomeDecisionReconcile.AnsweredKeep).IsEmpty);
        _ = Assert.Single(HomeDecisionReconcile.Plan([], [], _held, _now + HomeDecisionReconcile.AnsweredKeep + TimeSpan.FromMinutes(1)).Cleared);
        Assert.True(HomeDecisionReconcile.Plan([See(_review, Boards)], [], _held, _now.AddDays(90)).IsEmpty);
    }

    [Fact]
    public void A_muted_row_is_neither_answered_nor_reopened()
    {
        _ = Pass(ThreeSurfaces());
        _held = [_held[0] with { State = HomeState.Muted }];

        var plan = Pass([See(_review, Reviews, answered: true), See(_review, Boards)]);

        Assert.Empty(plan.Settled);
        Assert.Empty(Pass([See(_review, Boards, head: "def456")]).Reopened);
        Assert.Equal(HomeState.Muted, Assert.Single(_held).State);
    }

    [Fact]
    public void A_surface_that_says_answered_settles_it_while_the_others_still_report_it()
    {
        _ = Pass(ThreeSurfaces());

        var plan = Pass([See(_review, Reviews), See(_review, Boards), See(_review, Meta, answered: true)]);

        _ = Assert.Single(plan.Settled);
        Assert.Equal(Meta, Assert.Single(_held).Decision!.AnsweredOn);
        Assert.Empty(Open());
    }

    [Fact]
    public void A_materially_changed_fact_reopens_it_at_a_higher_version()
    {
        _ = Pass(ThreeSurfaces());
        _ = Pass(AnsweredOnReviews());
        var settled = Assert.Single(_held);

        var plan = Pass(ThreeSurfaces(head: "def456"));   // new commits: the head moved

        Assert.Equal(settled.Id, Assert.Single(plan.Reopened).Id);
        var row = Assert.Single(Open());
        Assert.True(row.Version > settled.Version);
        Assert.Null(row.Decision!.AnsweredOn);
        Assert.NotEqual(settled.Decision!.Digest, row.Decision.Digest, StringComparer.Ordinal);
        Assert.Null(row.DoneAt);
    }

    [Fact]
    public void A_new_read_time_or_title_is_not_a_material_change()
    {
        _ = Pass(ThreeSurfaces());
        _ = Pass(AnsweredOnReviews());

        var later = HomeDecisionReconcile.Plan([See(_review, Boards, title: "Review requested (edited)"), See(_review, Meta)], [], _held, _now.AddDays(2));

        Assert.True(later.IsEmpty);
    }

    [Fact]
    public void A_rebuild_mid_way_replays_to_the_same_rows_and_the_next_pass_writes_nothing()
    {
        var plans = new List<HomePlan> { Pass(ThreeSurfaces()), Pass(AnsweredOnReviews()) };
        var before = _held;

        IReadOnlyList<HomeRow> rebuilt = [];
        foreach (var plan in plans)
        {
            rebuilt = HomePlanFold.Apply(rebuilt, plan);   // the projector folds the same events again
        }

        Assert.Equal(before.Select(static r => (r.Id, r.Version, r.State, r.Decision!.Digest, r.Decision.AnsweredOn)), rebuilt.Select(static r => (r.Id, r.Version, r.State, r.Decision!.Digest, r.Decision.AnsweredOn)));
        _held = rebuilt;
        Assert.True(Pass([See(_review, Boards), See(_review, Meta)]).IsEmpty);
        Assert.Empty(Pass(ThreeSurfaces()).Reopened);
        Assert.Empty(Open());
    }

    [Fact]
    public void A_source_that_was_not_read_keeps_its_surface_and_clears_nothing()
    {
        _ = Pass(ThreeSurfaces());

        var plan = Pass([See(_review, Boards), See(_review, Meta)], new HomeSourceRead(Reviews, Ok: false, "GitHub did not answer"));

        Assert.True(plan.IsEmpty);
        Assert.Equal(3, Assert.Single(Open()).Decision!.Surfaces.Count);
    }

    [Fact]
    public void With_every_source_down_the_row_stays()
    {
        _ = Pass(ThreeSurfaces());

        var plan = Pass([], new HomeSourceRead(Reviews, Ok: false, "down"), new HomeSourceRead(Boards, Ok: false, "down"), new HomeSourceRead(Meta, Ok: false, "down"));

        Assert.True(plan.IsEmpty);
        _ = Assert.Single(Open());
    }

    [Fact]
    public void A_fact_a_down_source_gave_is_kept_so_its_outage_reopens_nothing()
    {
        _ = Pass([See(_review, Reviews, head: "abc123"), See(_review, Boards, head: null)]);
        _ = Pass([See(_review, Reviews, head: "abc123", answered: true), See(_review, Boards, head: null)]);

        var plan = Pass([See(_review, Boards, head: null)], new HomeSourceRead(Reviews, Ok: false, "down"));

        Assert.Empty(plan.Reopened);
        Assert.Empty(Open());
    }

    [Fact]
    public void Two_different_decisions_on_one_pull_request_stay_two_rows_and_answer_apart()
    {
        _ = Pass([See(_review, Reviews), See(_ci, Boards), See(_review, Boards)]);

        Assert.Equal(["need:" + _ci, "need:" + _review], [.. Open().Select(static r => r.Id.Value)]);

        _ = Pass([See(_review, Reviews, answered: true), See(_ci, Boards), See(_review, Boards)]);   // the review is answered, the red CI is not

        Assert.Equal("need:" + _ci, Assert.Single(Open()).Id.Value);
    }

    [Fact]
    public void A_decision_no_surface_reports_any_more_is_cleared_and_an_answered_one_is_never_raised()
    {
        _ = Pass(ThreeSurfaces());

        var gone = Pass([]);

        Assert.Equal("need:" + _review, Assert.Single(gone.Cleared).Value);
        Assert.Empty(_held);
        Assert.True(Pass([See(_review, Meta, answered: true)]).IsEmpty);
    }

    [Fact]
    public void A_new_surface_on_an_open_decision_changes_the_row_once()
    {
        _ = Pass([See(_review, Reviews)]);

        var plan = Pass([See(_review, Reviews), See(_review, Boards)]);

        var changed = Assert.Single(plan.Changed).Row;
        Assert.Equal(2, changed.Version);
        Assert.Equal([Boards, Reviews], [.. changed.Decision!.Surfaces.Select(static s => s.Source)]);
        Assert.Empty(plan.Raised);
    }

    [Fact]
    public void The_key_is_built_from_stable_facts_and_the_digest_from_the_named_fields()
    {
        Assert.Equal("pr:jthorare/agentic-workflow#3120/review-requested", HomeDecisionIdentity.PullRequest("JThorare/Agentic-Workflow", 3120, "review-requested"));
        Assert.Equal("run:nightly@7/ask/2", HomeDecisionIdentity.RunNode("nightly@7", "ask", 2));
        Assert.Equal("meta:aw-dec17/q12", HomeDecisionIdentity.MetaQuestion("aw-dec17", 12));
        Assert.False(HomeDecisionIdentity.Same(_review, _ci));
        Assert.Equal(new HomeDecisionFacts("1", "abc", ["no", "yes"]).Digest(), new HomeDecisionFacts("1", "abc", ["yes", "no"]).Digest());
        Assert.NotEqual(new HomeDecisionFacts("1", "abc").Digest(), new HomeDecisionFacts("2", "abc").Digest(), StringComparer.Ordinal);
        Assert.Equal("abc", HomeDecisionFacts.None.Over(new HomeDecisionFacts(Head: "abc")).Head);
    }

    private static HomeSighting Question(string team, DateTimeOffset since, string asked, bool answered = false)
    {
        var seen = See(HomeDecisionIdentity.MetaQuestion(team, 3), Meta, answered: answered);
        return seen with { Row = seen.Row with { Since = since }, Facts = new HomeDecisionFacts(Version: asked) };
    }

    private static HomeSourceRead ReadOf(string team) => new(Meta, Ok: true) { KeyPrefix = HomeDecisionIdentity.MetaTeam(team) };

    [Fact]
    public void A_question_asked_again_has_the_age_of_the_new_ask()
    {
        var monday = HomeRowSamples.Since;
        var friday = monday.AddDays(4);
        _ = Pass([Question("aw-dec17", monday, "1")]);
        _ = Pass([Question("aw-dec17", monday, "1", answered: true)]);

        var plan = Pass([Question("aw-dec17", friday, "2")]);

        var changed = Assert.Single(plan.Changed);
        Assert.Equal((friday, true), (changed.Row.Since, changed.Restarted));
        Assert.Equal(friday, Assert.Single(Open()).Since);
    }

    [Fact]
    public void An_answered_row_of_a_team_that_is_no_longer_read_is_cleared_when_it_is_old()
    {
        _ = Pass([Question("aw-dec17", HomeRowSamples.Since, "1")]);
        _ = Pass([Question("aw-dec17", HomeRowSamples.Since, "1", answered: true)]);
        var old = _now + HomeDecisionReconcile.AnsweredKeep + TimeSpan.FromMinutes(1);

        Assert.True(HomeDecisionReconcile.Plan([], [ReadOf("aw-dec17") with { Ok = false }], _held, old).IsEmpty);
        Assert.True(HomeDecisionReconcile.Plan([], [ReadOf("aw-dec18")], _held, _now + HomeDecisionReconcile.AnsweredKeep).IsEmpty);
        _ = Assert.Single(HomeDecisionReconcile.Plan([], [ReadOf("aw-dec18")], _held, old).Cleared);
    }
}

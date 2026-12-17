using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Home;

/// <summary>
/// One Needs You queue (issue 5250): the same decision from three surfaces is one row, one answer takes it off Home for all of them, an unchanged replay does not
/// bring it back and a materially changed fact does. A source that can't be read clears nothing, and two blockers on one pull request stay two rows.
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

        var answered = Pass([See(_review, Boards), See(_review, Meta)]);   // the Reviews list no longer has it: the owner reviewed there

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
    public void A_surface_that_says_answered_settles_it_while_the_others_still_report_it()
    {
        _ = Pass(ThreeSurfaces());

        var plan = Pass([See(_review, Reviews), See(_review, Boards), See(_review, Meta, answered: true)]);

        Assert.Single(plan.Settled);
        Assert.Equal(Meta, Assert.Single(_held).Decision!.AnsweredOn);
        Assert.Empty(Open());
    }

    [Fact]
    public void A_materially_changed_fact_reopens_it_at_a_higher_version()
    {
        _ = Pass(ThreeSurfaces());
        _ = Pass([See(_review, Boards), See(_review, Meta)]);
        var settled = Assert.Single(_held);

        var plan = Pass(ThreeSurfaces(head: "def456"));   // new commits: the head moved

        Assert.Equal(settled.Id, Assert.Single(plan.Reopened).Id);
        var row = Assert.Single(Open());
        Assert.True(row.Version > settled.Version);
        Assert.Null(row.Decision!.AnsweredOn);
        Assert.NotEqual(settled.Decision!.Digest, row.Decision.Digest);
        Assert.Null(row.DoneAt);
    }

    [Fact]
    public void A_new_read_time_or_title_is_not_a_material_change()
    {
        _ = Pass(ThreeSurfaces());
        _ = Pass([See(_review, Boards), See(_review, Meta)]);

        var later = HomeDecisionReconcile.Plan([See(_review, Boards, title: "Review requested (edited)"), See(_review, Meta)], [], _held, _now.AddDays(2));

        Assert.True(later.IsEmpty);
    }

    [Fact]
    public void A_rebuild_mid_way_replays_to_the_same_rows_and_the_next_pass_writes_nothing()
    {
        var plans = new List<HomePlan> { Pass(ThreeSurfaces()), Pass([See(_review, Boards), See(_review, Meta)]) };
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
        Assert.Single(Open());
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

        _ = Pass([See(_ci, Boards), See(_review, Boards)]);   // the review is answered, the red CI is not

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
        Assert.Equal("meta:default/q12", HomeDecisionIdentity.MetaQuestion(team: null, 12));
        Assert.False(HomeDecisionIdentity.Same(_review, _ci));
        Assert.Equal(new HomeDecisionFacts("1", "abc", ["no", "yes"]).Digest(), new HomeDecisionFacts("1", "abc", ["yes", "no"]).Digest());
        Assert.NotEqual(new HomeDecisionFacts("1", "abc").Digest(), new HomeDecisionFacts("2", "abc").Digest());
        Assert.Equal("abc", HomeDecisionFacts.None.Over(new HomeDecisionFacts(Head: "abc")).Head);
    }
}

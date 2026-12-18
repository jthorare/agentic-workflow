using Aw.Kernel.Testing;
using Aw.Sindri.Core.DigestPlans;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Digests;

/// <summary>What waits on the owner, from Home and the needs-you list, each thing once (issue 5255).</summary>
[Lane(TestLane.Unit)]
public sealed class DigestOpensTests
{
    private const string Asked = "question:nightly@3:12:ask";

    [Fact]
    public void A_question_on_both_lists_is_one_decision_that_opens_the_question()
    {
        var open = Assert.Single(DigestOpens.Of([Decision("need:q", new HomeSurface("workflow-questions", Asked))], [Listed(Asked, NeedsYouKind.Question, "workflow-run/nightly@3:12")]));

        Assert.Equal(("need:q", null, "workflow-run/nightly@3:12"), (open.Key, open.FailureOf, open.Route));
        Assert.Equal("billing", open.Project);
    }

    [Fact]
    public void A_question_home_has_not_taken_yet_is_still_a_decision()
    {
        var open = Assert.Single(DigestOpens.Of([], [Listed(Asked, NeedsYouKind.Question, "workflow-run/nightly@3:12")]));

        Assert.Equal((Asked, null), (open.Key, open.FailureOf));
    }

    [Fact]
    public void A_decision_with_no_page_of_its_own_opens_home() =>
        Assert.Equal("home/needs-you", Assert.Single(DigestOpens.Of([Decision("need:m", new HomeSurface("aw-meta", "q12"))], [])).Route);

    [Fact]
    public void An_answered_decision_is_not_open()
    {
        var row = Decision("need:q", new HomeSurface("aw-meta", "q12"));

        Assert.Empty(DigestOpens.Of([row with { Decision = row.Decision! with { AnsweredOn = "aw-meta" } }], []));
    }

    [Fact]
    public void A_changed_ask_gets_a_new_mark_and_a_new_rank_does_not()
    {
        var row = Decision("need:q", new HomeSurface("aw-meta", "q12"));
        var changed = row with { Decision = row.Decision! with { Digest = "other" } };
        var moved = row with { Version = 9, Rank = row.Rank with { Position = 4 } };

        Assert.NotEqual(Mark(row), Mark(changed), StringComparer.Ordinal);
        Assert.Equal(Mark(row), Mark(moved));
    }

    [Fact]
    public void A_failed_scheduled_run_and_a_failed_service_name_what_failed()
    {
        var run = FailedRun("nightly@3:12", "schedule");

        var open = DigestOpens.Of([run], [Listed("failure:service:index-sync", NeedsYouKind.Failure, "service/index-sync")]);

        Assert.Equal([("workflow:nightly", "workflow-run/nightly@3:12"), ("service:index-sync", "service/index-sync")], open.Select(static o => (o.FailureOf, o.Route)));
    }

    [Theory]
    [InlineData("manual by human:ui")]
    [InlineData("workflow_call")]
    [InlineData("rerun by human:ui")]
    [InlineData("unknown trigger")]
    public void A_failed_run_no_schedule_started_is_a_failure_of_its_own(string startedBy)
    {
        var open = DigestOpens.Of([FailedRun("board-pipeline@1:1", startedBy), FailedRun("board-pipeline@1:2", startedBy)], []);

        Assert.Equal(
            [("sindri:run-failed:board-pipeline@1:1", "workflow-run/board-pipeline@1:1"), ("sindri:run-failed:board-pipeline@1:2", "workflow-run/board-pipeline@1:2")],
            open.Select(static o => (o.FailureOf, o.Route)));
    }

    [Fact]
    public void A_failed_run_row_with_no_word_on_what_started_it_is_a_failure_of_its_own() =>
        Assert.Equal("sindri:run-failed:nightly@3:12", Assert.Single(DigestOpens.Of([FailedRun("nightly@3:12", "schedule") with { Facts = [] }], [])).FailureOf);

    [Fact]
    public void A_connection_that_needs_a_new_sign_in_is_a_failure_of_its_own() =>
        Assert.Equal("connection:linear:work", Assert.Single(DigestOpens.Of([], [Listed("connection:linear:work", NeedsYouKind.Connection, "connections")])).FailureOf);

    [Fact]
    public void A_message_a_plain_review_and_a_note_are_not_in_a_digest()
    {
        var message = HomeRowSamples.Row("slack:dm:D1") with { Kind = HomeKind.Dm };

        Assert.Empty(DigestOpens.Of([message, HomeRowSamples.Row()], [Listed("workflow-notify:nightly@3:12:notify", NeedsYouKind.WorkflowNotify, "workflow-run/nightly@3:12")]));
    }

    private static HomeRow FailedRun(string run, string startedBy) => HomeRowSamples.Row(HomeRunRows.IdOf(WorkflowRunId.From(run)).Value) with
    {
        Kind = HomeKind.RunFailed,
        Facts = [new HomeFact(HomeFactKind.Why, "failed"), new HomeFact(HomeFactKind.Ref, run), new HomeFact(HomeFactKind.From, startedBy)],
    };

    private static string Mark(HomeRow row) => Assert.Single(DigestOpens.Of([row], [])).Mark;

    private static HomeRow Decision(string id, HomeSurface surface) => HomeRowSamples.Row(id) with
    {
        Kind = HomeKind.Question,
        Decision = new HomeDecision("q", "digest", HomeDecisionFacts.None, [surface], [], HomeUrgency.Blocking, "Answer the question", Project: "billing"),
    };

    private static NeedsYouRow Listed(string id, NeedsYouKind kind, string route)
    {
        var row = A.NeedsYouRow().Build();
        return row with { Id = NeedsYouRowId.From(id), Kind = kind, Open = row.Open with { Route = route } };
    }
}

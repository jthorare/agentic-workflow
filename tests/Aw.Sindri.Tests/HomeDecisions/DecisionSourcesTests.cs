using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>The two decision sources that are real on main (issue 5250): a workflow run's unanswered question, read from the needs-you view, and the aw-meta owner queue.</summary>
[Lane(TestLane.Unit)]
public sealed class DecisionSourcesTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(WorkflowSlug.From("nightly"), 2, 7);
    private static readonly NodeId _ask = NodeId.From("ask");
    private static readonly DateTimeOffset _now = HomeRowSamples.Since;

    private readonly ViewsHarness _v = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_unanswered_workflow_question_is_one_sighting_keyed_by_run_and_node()
    {
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(_run, _ask, "Ship the release?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow"));

        var read = await new WorkflowQuestionSource(_v.Views).Read(_now, Token);

        Assert.True(read.Read.Ok);
        var seen = Assert.Single(read.Sightings);
        Assert.Equal(HomeDecisionIdentity.RunNode(_run.Value, _ask.Value), seen.Key);
        Assert.Equal(new HomeSurface(WorkflowQuestionSource.SourceName, $"question:{_run.Value}:{_ask.Value}"), seen.Surface);
        Assert.Equal((HomeKind.Question, "Ship the release?", HomeUrgency.Blocking), (seen.Row.Kind, seen.Row.Title, seen.Urgency));
        Assert.Equal("1", seen.Facts.Version);
        Assert.False(seen.Answered);
    }

    [Fact]
    public async Task An_answered_question_is_no_longer_reported_and_a_question_inside_a_loop_has_its_own_key()
    {
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(_run, _ask, "Ship a?", [], Default: null, TimeoutAt: null, "service:workflow"));
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(_run, _ask, "Ship b?", [], Default: null, TimeoutAt: null, "service:workflow") { Item = 2 });
        await _v.Fold(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(_run, _ask, "yes", "human"));

        var read = await new WorkflowQuestionSource(_v.Views).Read(_now, Token);

        Assert.Equal(HomeDecisionIdentity.RunNode(_run.Value, _ask.Value, 2), Assert.Single(read.Sightings).Key);
    }

    [Fact]
    public async Task An_open_meta_question_is_a_sighting_and_an_answered_one_says_so()
    {
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused"))
        {
            Board = new MetaBoardRead(Team: null, MetaReadOutcome.Database, [new MetaOwnerQuestion(12, "aw-dec17-skills", "Merge #5250 before the UI PR?", _now, Answer: null, AnsweredAt: null), new MetaOwnerQuestion(11, "aw-dec17-ui", "Old one", _now, "yes", _now)], [], [], Problem: null),
        };

        var read = await new MetaOwnerQueueSource(team, new PassThroughScrubber()).Read(_now, Token);

        Assert.True(read.Read.Ok);
        Assert.Equal(["meta:default/q12", "meta:default/q11"], [.. read.Sightings.Select(static s => s.Key)]);
        Assert.Equal([false, true], [.. read.Sightings.Select(static s => s.Answered)]);
        Assert.Equal(("Merge #5250 before the UI PR?", "aw-dec17-skills"), (read.Sightings[0].Row.Title, read.Sightings[0].Row.Facts[2].Text));
    }

    [Fact]
    public async Task A_box_without_aw_meta_is_a_failed_read_with_its_reason_not_an_empty_queue()
    {
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused"));

        var read = await new MetaOwnerQueueSource(team, new PassThroughScrubber()).Read(_now, Token);

        Assert.False(read.Read.Ok);
        Assert.Equal("no aw-meta", read.Read.Reason);
        Assert.Empty(read.Sightings);
    }
}

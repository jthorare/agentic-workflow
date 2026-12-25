using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.NeedsYou;

/// <summary>The needs-you row of a graph 'notify' node: a finished run's note waits until the owner opens the run or dismisses it, a cancelled run's note goes (issue 5368), and folding the same events again changes nothing.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowNotifyRowsTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@3:12");
    private static readonly WorkflowRunId _other = WorkflowRunId.From("nightly@3:13");
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly NodeId _notify = NodeId.From("notify");
    private readonly ViewsHarness _v = new();
    private long _sequence;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LedgerEvent Event<TPayload>(string type, TPayload payload) => Recorded.Of(_v.Slice.Events, type, payload, ++_sequence);

    private LedgerEvent Notify(WorkflowRunId run, string title = "Drifted", string? body = "2 contracts changed") =>
        Event(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(run, _notify, title, body, "service:workflow"));

    private async Task<IReadOnlyList<NeedsYouRowRecord>> Rows() => (await _v.Views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, Token)).Value;

    [Fact]
    public async Task A_notify_note_is_a_needs_you_row_naming_its_run_and_node()
    {
        var notify = Notify(_run);
        await _v.Apply([notify]);

        var row = Assert.Single(await Rows());

        Assert.Equal("workflow-notify:nightly@3:12:notify", row.Row.Id.Value);
        Assert.Equal(NeedsYouKind.WorkflowNotify, row.Row.Kind);
        Assert.Equal(new NeedsYouSubject(SubjectKind.WorkflowRun, SubjectId.From("nightly.3:12")), row.Row.Subject);
        Assert.Equal("Drifted", row.Row.Title);
        Assert.Equal("2 contracts changed", row.Row.Reason);
        Assert.Equal(notify.Sequence, row.Sequence);
    }

    [Fact]
    public async Task Every_item_of_a_loop_has_its_own_row_and_clearing_takes_them_all()
    {
        var first = Event(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(_run, _notify, "Drifted", Body: null, "service:workflow") { Item = 1 });
        var second = Event(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(_run, _notify, "Drifted", Body: null, "service:workflow") { Item = 2 });
        await _v.Apply([first, second]);
        var shown = await Rows();

        await _v.Apply([Cleared(_run, second.Sequence)]);

        Assert.Equal(["workflow-notify:nightly@3:12:notify:1", "workflow-notify:nightly@3:12:notify:2"], shown.Select(static r => r.Row.Id.Value).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Empty(await Rows());
    }

    [Fact]
    public async Task A_note_without_a_body_is_a_row_with_the_title_only()
    {
        await _v.Apply([Notify(_run, "Done", body: null)]);

        var row = Assert.Single(await Rows());

        Assert.Equal("Done", row.Row.Title);
    }

    [Fact]
    public async Task A_quiet_note_raises_no_row_and_another_note_of_the_same_run_still_does()
    {
        var quiet = Event(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(_run, NodeId.From("say_done"), "Nothing drifted", Body: null, "service:workflow", Quiet: true));
        await _v.Apply([quiet, Notify(_run)]);

        var row = Assert.Single(await Rows());

        Assert.Equal("workflow-notify:nightly@3:12:notify", row.Row.Id.Value);
    }

    private LedgerEvent Finished(WorkflowRunId run, string status = "succeeded") =>
        Event(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, status, Error: null, "service:workflow", WorkflowRunMode.Live));

    private LedgerEvent Cleared(WorkflowRunId run, long through) =>
        Event(EventTypes.WorkflowNotesCleared, new WorkflowNotesClearedPayload(run, through, "human:cli"));

    [Theory]
    [InlineData("succeeded")]
    [InlineData("failed")]
    public async Task The_row_stays_when_its_run_finishes(string status)
    {
        await _v.Apply([Notify(_run), Finished(_run, status)]);

        var row = Assert.Single(await Rows());   // #5368: a workflow whose last step is 'notify' would leave nothing

        Assert.Equal("workflow-notify:nightly@3:12:notify", row.Row.Id.Value);
    }

    [Fact]
    public async Task The_row_clears_when_its_run_is_cancelled()
    {
        await _v.Apply([Notify(_run), Notify(_other), Event(EventTypes.WorkflowRunCancelled, new WorkflowRunCancelledPayload(_run, "owner stopped it", "human", WorkflowRunMode.Live))]);

        var row = Assert.Single(await Rows());

        Assert.Equal("workflow-notify:nightly@3:13:notify", row.Row.Id.Value);   // only the cancelled run's row went
    }

    [Fact]
    public async Task A_cleared_note_goes_and_stays_gone_when_the_same_events_fold_again()
    {
        var note = Notify(_run);
        LedgerEvent[] events = [note, Notify(_other), Finished(_run), Finished(_other), Cleared(_run, note.Sequence)];
        await _v.Apply(events);
        var first = await Rows();

        await _v.Apply(events);   // what 'sindri views rebuild' does

        Assert.Equal(["workflow-notify:nightly@3:13:notify"], first.Select(static r => r.Row.Id.Value), StringComparer.Ordinal);
        Assert.Equal(["workflow-notify:nightly@3:13:notify"], (await Rows()).Select(static r => r.Row.Id.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Clearing_takes_every_note_of_the_run_up_to_the_newest_one_seen()
    {
        var first = Notify(_run);
        var second = Event(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(_run, NodeId.From("tell"), "Second", Body: null, "service:workflow"));
        var unseen = Event(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(_run, NodeId.From("late"), "Late", Body: null, "service:workflow"));
        await _v.Apply([first, second, unseen, Cleared(_run, second.Sequence)]);

        var row = Assert.Single(await Rows());

        Assert.Equal("workflow-notify:nightly@3:12:late", row.Row.Id.Value);   // posted after the owner looked
    }

    [Fact]
    public async Task Clearing_a_runs_notes_leaves_its_question()
    {
        var note = Notify(_run);
        var question = Event(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(_run, NodeId.From("ask"), "Ship it?", [], Default: null, TimeoutAt: null, "service:workflow"));
        await _v.Apply([question, note, Cleared(_run, note.Sequence)]);

        var row = Assert.Single(await Rows());

        Assert.Equal(NeedsYouKind.Question, row.Row.Kind);
    }

    [Fact]
    public async Task The_row_offers_one_action_that_dismisses_it()
    {
        await _v.Apply([Notify(_run)]);

        var row = Assert.Single(await Rows()).Row;

        Assert.Equal(ActionId.From("MarkWorkflowRunSeen"), row.PrimaryAction);
        Assert.Equal(ActionId.From("MarkWorkflowRunSeen"), Assert.Single(row.Actions));
        Assert.Equal("sindri wf seen nightly@3:12", row.Cli);
    }

    [Fact]
    public async Task Folding_the_same_events_again_leaves_the_same_rows()
    {
        var events = new[] { Notify(_run), Event(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(_other, _workflow, 3, "{}", "human", WorkflowRunMode.Live)) };
        await _v.Apply(events);
        var first = await Rows();

        await _v.Apply(events);

        Assert.Equal(first.Select(static r => (r.Row.Id.Value, r.Sequence)), (await Rows()).Select(static r => (r.Row.Id.Value, r.Sequence)));
    }
}

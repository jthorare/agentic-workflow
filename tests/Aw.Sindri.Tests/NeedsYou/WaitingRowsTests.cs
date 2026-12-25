using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.NeedsYou;

/// <summary>The waiting line's row (issue 6245): its own id, gone when its note is cleared, its step ends or its run ends, and never taking a 'notify' node's note with it.</summary>
[Lane(TestLane.Unit)]
public sealed class WaitingRowsTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@3:12");
    private static readonly NodeId _draft = NodeId.From("draft");
    private readonly ViewsHarness _v = new();
    private long _sequence;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LedgerEvent Event<TPayload>(string type, TPayload payload) => Recorded.Of(_v.Slice.Events, type, payload, ++_sequence);

    private LedgerEvent Waiting() => Event(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(_run, _draft, "Step draft has waited", Body: null, "service:workflow") { Waiting = true });

    private LedgerEvent Waiting(int item) => Event(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(_run, _draft, "Step draft has waited", Body: null, "service:workflow") { Waiting = true, Item = item });

    private LedgerEvent Note() => Event(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(_run, NodeId.From("tell"), "Drifted", Body: null, "service:workflow"));

    private async Task<string[]> Ids() => [.. (await _v.Views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, Token)).Value.Select(static r => r.Row.Id.Value).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task The_line_has_its_own_row_of_the_note_kind()
    {
        await _v.Apply([Waiting()]);

        var row = Assert.Single((await _v.Views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, Token)).Value).Row;

        Assert.Equal(("workflow-waiting:nightly@3:12:draft", NeedsYouKind.WorkflowNotify), (row.Id.Value, row.Kind));
    }

    [Fact]
    public async Task Clearing_the_line_leaves_the_runs_own_note()
    {
        var note = Note();
        var line = Waiting();
        await _v.Apply([note, line, Event(EventTypes.WorkflowNotesCleared, new WorkflowNotesClearedPayload(_run, line.Sequence, "service:workflow") { Sequences = [line.Sequence] })]);

        Assert.Equal(["workflow-notify:nightly@3:12:tell"], await Ids(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_line_goes_when_its_step_finishes()
    {
        await _v.Apply([Note(), Waiting(), Event(EventTypes.WorkflowNodeFinished, new WorkflowNodeFinishedPayload(_run, _draft, 0, "succeeded", Truncated: false, "service:workflow"))]);

        Assert.Equal(["workflow-notify:nightly@3:12:tell"], await Ids(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_line_goes_when_its_step_fails()
    {
        await _v.Apply([Waiting(), Event(EventTypes.WorkflowNodeFailed, new WorkflowNodeFailedPayload(_run, _draft, 0, "boom", "service:workflow"))]);

        Assert.Empty(await Ids());
    }

    [Fact]
    public async Task Two_items_of_a_loop_each_keep_their_own_line_until_that_item_ends()
    {
        await _v.Apply([Waiting(1), Waiting(2)]);
        var both = await Ids();

        await _v.Apply([Event(EventTypes.WorkflowNodeFinished, new WorkflowNodeFinishedPayload(_run, _draft, 1, "succeeded", Truncated: false, "service:workflow"))]);

        Assert.Equal(["workflow-waiting:nightly@3:12:draft:1", "workflow-waiting:nightly@3:12:draft:2"], both, StringComparer.Ordinal);
        Assert.Equal(["workflow-waiting:nightly@3:12:draft:2"], await Ids(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_line_goes_when_its_run_finishes_and_the_runs_note_stays()
    {
        await _v.Apply([Note(), Waiting(), Event(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(_run, "succeeded", Error: null, "service:workflow", WorkflowRunMode.Live))]);

        Assert.Equal(["workflow-notify:nightly@3:12:tell"], await Ids(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_line_goes_when_its_run_is_cancelled()
    {
        await _v.Apply([Waiting(), Event(EventTypes.WorkflowRunCancelled, new WorkflowRunCancelledPayload(_run, "owner stopped it", "human", WorkflowRunMode.Live))]);

        Assert.Empty(await Ids());
    }
}

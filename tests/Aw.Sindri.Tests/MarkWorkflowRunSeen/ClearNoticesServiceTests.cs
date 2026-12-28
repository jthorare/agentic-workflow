using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.MarkWorkflowRunSeen;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.MarkWorkflowRunSeen;

/// <summary>"Clear all" clears the notes the person was shown, in one request (issue 5814).</summary>
[Lane(TestLane.Unit)]
public sealed class ClearNoticesServiceTests
{
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("watch");

    private readonly SliceHarness _h = new();
    private readonly ViewsHarness _v = new();
    private readonly ProjectorProgress _progress = new(new FakeTimeProvider(KnownInstants.Epoch));
    private long _sequence;

    public ClearNoticesServiceTests()
    {
        _progress.Publish(new ViewsStatus(1000, 1000, ProjectedAt: null, Rebuilding: false, Stalled: false, StalledAt: null, StalledType: null));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static WorkflowRunId Run(int occurrence) => WorkflowRunId.Of(_slug, 1, occurrence);

    private ClearNoticesService Service => new(new FixedCallerContextAccessor(A.Caller().Human().Build()), new WorkflowRunNotes(_v.Views, _progress, _h.Store, _h.Held, _h.Events));

    private async Task Note(WorkflowRunId run, string node = "notify", int minutes = 0)
    {
        var recorded = Recorded.Of(_v.Slice.Events, EventTypes.WorkflowNotify, new WorkflowNotifyPayload(run, NodeId.From(node), "Review watch", Body: null, "service:workflow"), ++_sequence);
        await _v.Apply([recorded with { Envelope = recorded.Envelope with { OccurredAt = KnownInstants.Epoch.AddMinutes(minutes) } }]);
    }

    private async Task<List<NeedsYouRow>> Rows() => [.. (await _v.Views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, Token)).Value.Select(static r => r.Row)];

    private static ShownNotice[] Shown(IEnumerable<NeedsYouRow> rows) => [.. rows.Select(static r => new ShownNotice(r.Id.Value, r.Since))];

    // the events the service recorded, folded into the view as the projector does
    private async Task Project()
    {
        foreach (var recorded in _h.Store.Events)
        {
            await _v.Apply([recorded with { Sequence = ++_sequence }]);
        }
    }

    [Fact]
    public async Task One_request_clears_every_note_shown_and_nothing_that_came_after()
    {
        _ = await _h.HoldLease();
        await Note(Run(1));
        await Note(Run(1), "tell");
        await Note(Run(2));
        var shown = Shown(await Rows());
        await Note(Run(3), minutes: 5);              // arrives during the clear: another run
        await Note(Run(2), "later", minutes: 5);     // the same run, another step
        await Note(Run(1), "tell", minutes: 5);      // the same row posted again

        var result = await Service.Handle(new ClearNoticesRequest(shown), Token);
        await Project();

        Assert.Equal(2, result.Value.Cleared);
        Assert.Equal(
            ["workflow-notify:watch@1:1:tell", "workflow-notify:watch@1:2:later", "workflow-notify:watch@1:3:notify"],
            (await Rows()).Select(static r => r.Id.Value).Order(StringComparer.Ordinal),
            StringComparer.Ordinal);
    }

    [Fact]
    public async Task Dismissing_the_newer_note_leaves_the_older_note_of_the_same_run()
    {
        _ = await _h.HoldLease();
        await Note(Run(1));
        await Note(Run(1), "tell", minutes: 1);
        var newer = Assert.Single(await Rows(), static row => row.Id.Value.EndsWith(":tell", StringComparison.Ordinal));

        var result = await Service.Handle(new ClearNoticesRequest(Shown([newer])), Token);
        await Project();

        Assert.Equal(1, result.Value.Cleared);
        Assert.Equal("workflow-notify:watch@1:1:notify", Assert.Single(await Rows()).Id.Value);
    }

    [Fact]
    public async Task Clear_all_after_dismiss_still_clears_the_older_note_before_the_view_catches_up()
    {
        _ = await _h.HoldLease();
        await Note(Run(1));
        await Note(Run(1), "tell", minutes: 1);
        var rows = await Rows();
        var newer = Assert.Single(rows, static row => row.Id.Value.EndsWith(":tell", StringComparison.Ordinal));

        _ = await Service.Handle(new ClearNoticesRequest(Shown([newer])), Token);
        _ = await Service.Handle(new ClearNoticesRequest(Shown(rows)), Token);
        await Project();

        Assert.Empty(await Rows());
    }

    [Fact]
    public async Task A_failed_append_is_reported_and_leaves_that_runs_notes()
    {
        _ = await _h.HoldLease();
        await Note(Run(1));
        await Note(Run(2));
        var appends = 0;
        _h.Store.FailAppend = _ => ++appends > 1 ? SindriErrors.NotRunning.With("the ledger is closed") : null;

        var result = await Service.Handle(new ClearNoticesRequest(Shown(await Rows())), Token);
        await Project();

        Assert.True(result.IsError);
        _ = Assert.Single(_h.Store.Events);
        _ = Assert.Single(await Rows());
    }

    [Fact]
    public async Task An_empty_list_records_nothing()
    {
        _ = await _h.HoldLease();
        await Note(Run(1));

        var result = await Service.Handle(new ClearNoticesRequest([]), Token);

        Assert.Equal(0, result.Value.Cleared);
        Assert.Empty(_h.Store.Events);
    }
}

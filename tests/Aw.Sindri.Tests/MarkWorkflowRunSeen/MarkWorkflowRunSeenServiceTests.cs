using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.MarkWorkflowRunSeen;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.MarkWorkflowRunSeen;

/// <summary>E1 (Home spec 2026-11-12 §3.2): the owner opening a failed live run marks it seen, so its Home row clears, and marking any run clears its notes from Needs you (issue 5368). A session can't; a run that did not fail live is left alone; an unknown run is not found.</summary>
[Lane(TestLane.Unit)]
public sealed class MarkWorkflowRunSeenServiceTests
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("nightly");

    private static readonly ViewsStatus _caughtUp = new(1000, 1000, ProjectedAt: null, Rebuilding: false, Stalled: false, StalledAt: null, StalledType: null);   // ahead of every event these tests append

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly SliceHarness _h = new();
    private readonly ViewsHarness _v = new();
    private readonly ProjectorProgress _progress;
    private long _sequence;

    public MarkWorkflowRunSeenServiceTests()
    {
        _runs = new InMemoryWorkflowRunStore(_clock);
        _progress = new ProjectorProgress(_clock);
        _progress.Publish(_caughtUp);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private MarkWorkflowRunSeenService As(CallerContext caller) => new(_runs, new FixedCallerContextAccessor(caller), _clock, new WorkflowRunNotes(_v.Views, _progress, _h.Store, _h.Held, _h.Events));

    private async Task<long> Note(WorkflowRunId run, string node = "notify")
    {
        await _v.Apply([Recorded.Of(_v.Slice.Events, EventTypes.WorkflowNotify, new WorkflowNotifyPayload(run, NodeId.From(node), "Daily digest", Body: null, "service:workflow"), ++_sequence)]);
        return _sequence;
    }

    private async Task<WorkflowRunId> Insert(int occurrence, WorkflowRunStatus status, string mode = WorkflowRunMode.Live)
    {
        var id = WorkflowRunId.Of(_slug, 1, occurrence);
        _ = (await _runs.Insert(new WorkflowRun(id, _id, 1, """{"kind":"manual"}""", status, Outputs: null, Error: "boom", ItemId: null, KnownInstants.Epoch, KnownInstants.Epoch.AddMinutes(1), mode), Token)).Value;
        return id;
    }

    [Fact]
    public async Task The_owner_marks_a_failed_run_seen_at_the_clock_time()
    {
        var run = await Insert(1, WorkflowRunStatus.Failed);
        _clock.Advance(TimeSpan.FromHours(3));

        var result = await As(A.Caller().Human().Build()).Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.True(result.Value.Marked);
        Assert.Equal(_clock.GetUtcNow(), (await _runs.Get(run, Token)).Value.SeenAt);
    }

    [Fact]
    public async Task A_session_is_refused_and_the_run_stays_unseen()
    {
        var run = await Insert(1, WorkflowRunStatus.Failed);

        var result = await As(A.Caller().Session().Build()).Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Null((await _runs.Get(run, Token)).Value.SeenAt);
    }

    [Theory]
    [InlineData(WorkflowRunStatus.Succeeded, WorkflowRunMode.Live, 2)]
    [InlineData(WorkflowRunStatus.Failed, WorkflowRunMode.Test, 500)]
    public async Task A_run_that_did_not_fail_live_is_left_alone_and_answers_ok(WorkflowRunStatus status, string mode, int occurrence)
    {
        var run = await Insert(occurrence, status, mode);

        var result = await As(A.Caller().Human().Build()).Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.False(result.Value.Marked);
        Assert.Null((await _runs.Get(run, Token)).Value.SeenAt);
    }

    [Theory]
    [InlineData(WorkflowRunStatus.Succeeded)]
    [InlineData(WorkflowRunStatus.Failed)]
    [InlineData(WorkflowRunStatus.Running)]
    public async Task Marking_a_run_with_notes_records_that_they_are_cleared(WorkflowRunStatus status)
    {
        _ = await _h.HoldLease();
        var run = await Insert(1, status);
        _ = await Note(run);
        var newest = await Note(run, "tell");
        _ = await Note(WorkflowRunId.Of(_slug, 1, 2));   // another run's note is not this run's

        var result = await As(A.Caller().Human().Build()).Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.True(result.Value.Marked);
        var recorded = Assert.Single(_h.Store.Events);
        Assert.Equal((EventTypes.WorkflowNotesCleared, string.Create(CultureInfo.InvariantCulture, $"workflow.notes.cleared:nightly@1:1:{newest}")), (recorded.Envelope.Type, recorded.IdempotencyKey));
        var payload = JsonNode.Parse(recorded.Envelope.Payload)!;
        Assert.Equal(("nightly@1:1", newest), (payload["run"]!.GetValue<string>(), payload["through"]!.GetValue<long>()));
        Assert.StartsWith("human:", payload["by"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Marking_twice_before_the_view_catches_up_records_one_event()
    {
        _ = await _h.HoldLease();
        var run = await Insert(1, WorkflowRunStatus.Succeeded);
        _ = await Note(run);
        var service = As(A.Caller().Human().Build());

        _ = await service.Handle(new MarkWorkflowRunSeenRequest(run), Token);
        var again = await service.Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.True(again.IsSuccess);
        _ = Assert.Single(_h.Store.Events);
    }

    [Fact]
    public async Task A_run_without_notes_records_nothing()
    {
        _ = await _h.HoldLease();
        var run = await Insert(1, WorkflowRunStatus.Succeeded);

        var result = await As(A.Caller().Human().Build()).Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.False(result.Value.Marked);
        Assert.Empty(_h.Store.Events);
    }

    [Fact]
    public async Task Marking_during_a_views_rebuild_says_so_instead_of_nothing_to_mark()
    {
        _ = await _h.HoldLease();
        var run = await Insert(1, WorkflowRunStatus.Succeeded);   // its note is not replayed into the view yet
        _progress.Publish(_caughtUp with { Cursor = 0, Rebuilding = true });

        var result = await As(A.Caller().Human().Build()).Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.Equal(SindriErrors.ViewsRebuilding.Code, result.Error.Code);
        Assert.Empty(_h.Store.Events);
    }

    [Fact]
    public async Task A_stalled_view_refuses_the_notes_and_still_marks_the_failed_run()
    {
        _ = await _h.HoldLease();
        var run = await Insert(1, WorkflowRunStatus.Failed);
        _progress.Publish(_caughtUp with { Cursor = 3, Stalled = true, StalledAt = 4, StalledType = "item.created" });

        var result = await As(A.Caller().Human().Build()).Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.Equal(SindriErrors.ViewsStalled.Code, result.Error.Code);
        _ = Assert.NotNull((await _runs.Get(run, Token)).Value.SeenAt);
    }

    [Fact]
    public async Task A_session_can_not_clear_notes()
    {
        _ = await _h.HoldLease();
        var run = await Insert(1, WorkflowRunStatus.Succeeded);
        _ = await Note(run);

        var result = await As(A.Caller().Session().Build()).Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.Equal("SND-AUTH-002", result.Error.Code);
        Assert.Empty(_h.Store.Events);
    }

    [Fact]
    public async Task Notes_are_not_cleared_without_the_lease()
    {
        var run = await Insert(1, WorkflowRunStatus.Succeeded);
        _ = await Note(run);

        var result = await As(A.Caller().Human().Build()).Handle(new MarkWorkflowRunSeenRequest(run), Token);

        Assert.Equal(SindriErrors.NotRunning.Code, result.Error.Code);
    }

    [Fact]
    public async Task An_unknown_run_is_not_found()
    {
        var result = await As(A.Caller().Human().Build()).Handle(new MarkWorkflowRunSeenRequest(WorkflowRunId.Of(_slug, 1, 9)), Token);

        Assert.Equal(SindriErrors.GraphRunNotFound.Code, result.Error.Code);
    }
}

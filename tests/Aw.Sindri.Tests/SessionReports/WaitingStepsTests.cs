using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Workflow;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>An agent step that waits for its own background command gets one line on Needs you after the limit, and loses it when the agent goes on (issue 6245).</summary>
[Lane(TestLane.Unit)]
public sealed class WaitingStepsTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@3:12");
    private readonly SessionHarness _s = new();
    private readonly InMemoryWorkflowRunStore _runs;

    public WaitingStepsTests()
    {
        _runs = new InMemoryWorkflowRunStore(_s.Views.Slice.Clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class NoInstances : IInstanceReader
    {
        public ValueTask<Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<InstanceView>>(WorkflowErrors.InstanceNotFound.With(address.Value));
    }

    // Each call is a new process's worth of instances over the same files and ledger.
    private WaitingSteps Sweeper(LaunchLiveness? liveness = null)
    {
        var views = new LaunchViews(_s.Views.Views);
        var lines = new WaitingLines(views, _runs, new IdleReads(_s.Files, new InMemorySessionSnapshot()), new StepTakeovers(views, new NoInstances(), _s.Files),
            _s.Views.Slice.Store, _s.Views.Slice.Held, _s.Views.Slice.Events);
        return new WaitingSteps(liveness ?? _s.Liveness, _s.Files, _s.Views.Slice.Profiles, _s.Views.Slice.Clock, lines);
    }

    private async Task Waiting(WorkflowRunStatus status = WorkflowRunStatus.Running, LaunchId? launch = null, int loopItem = 0)
    {
        var id = launch ?? A.FirstLaunchId;
        await _s.Started(launch: id, run: _run.Value, node: "draft", loopItem: loopItem);
        _ = (await _runs.Insert(new WorkflowRun(_run, WorkflowId.From("WF-00000000000000000000000000000001"), 3, """{"kind":"manual"}""", status, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null, WorkflowRunMode.Live), Token)).Value;
        _s.Liveness.Beat(id, _s.Now);
        _s.Files.Wait(id, _s.Now);
    }

    private async Task<int> SweepAfter(TimeSpan wait, LaunchId? launch = null)
    {
        _s.Views.Slice.Clock.Advance(wait);
        _s.Liveness.Beat(launch ?? A.FirstLaunchId, _s.Now);
        return await Sweeper().Sweep(Token);
    }

    private IReadOnlyList<LedgerEvent> Recorded => _s.Views.Slice.Store.Events;

    [Fact]
    public async Task A_step_waiting_59_minutes_gets_no_line_and_one_waiting_61_gets_exactly_one()
    {
        await Waiting();
        var since = _s.Now;

        var early = await SweepAfter(TimeSpan.FromMinutes(59));
        var due = await SweepAfter(TimeSpan.FromMinutes(2));
        var later = await SweepAfter(TimeSpan.FromHours(2));

        Expect.Equal((0, 1, 0), (early, due, later));
        var recorded = Assert.Single(Recorded);
        var note = _s.Views.Slice.Events.Payload<WorkflowNotifyPayload>(recorded).Value;
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"workflow.notify:nightly@3:12:draft:waiting:{since.ToUnixTimeMilliseconds()}");
        Expect.Equal((key, true), (recorded.IdempotencyKey, note.Waiting));
        Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Step draft of nightly has waited since {since:HH:mm} for its own background command"), note.Title);
    }

    // A command that hangs in the foreground never ends the turn, so the Stop hook writes nothing: the tool call's own start is the wait's start.
    private async Task Hanging()
    {
        await _s.Started(launch: A.FirstLaunchId, run: _run.Value, node: "draft", loopItem: 0);
        _ = (await _runs.Insert(new WorkflowRun(_run, WorkflowId.From("WF-00000000000000000000000000000001"), 3, """{"kind":"manual"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null, WorkflowRunMode.Live), Token)).Value;
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.RunTool(A.FirstLaunchId, _s.Now);
    }

    [Fact]
    public async Task A_command_that_has_run_59_minutes_gets_no_line_and_one_that_has_run_61_gets_exactly_one()
    {
        await Hanging();
        var since = _s.Now;

        var early = await SweepAfter(TimeSpan.FromMinutes(59));
        var due = await SweepAfter(TimeSpan.FromMinutes(2));
        var later = await SweepAfter(TimeSpan.FromHours(2));

        Expect.Equal((0, 1, 0), (early, due, later));
        var note = _s.Views.Slice.Events.Payload<WorkflowNotifyPayload>(Assert.Single(Recorded)).Value;
        Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Step draft of nightly has waited since {since:HH:mm} for one command or tool call to return"), note.Title);
    }

    [Fact]
    public async Task The_line_of_a_hanging_command_is_cleared_when_the_command_returns()
    {
        await Hanging();
        _ = await SweepAfter(TimeSpan.FromMinutes(61));
        var line = Assert.Single(Recorded).Sequence;

        _s.Files.SetToolRunning(A.FirstLaunchId, running: false);
        _ = await SweepAfter(TimeSpan.FromSeconds(10));

        var cleared = _s.Views.Slice.Events.Payload<WorkflowNotesClearedPayload>(Assert.Single(Recorded, static e => e.Envelope.Type == EventTypes.WorkflowNotesCleared)).Value;
        Expect.Equal((_run, line), (cleared.Run, Assert.Single(cleared.Sequences!)));
    }

    [Fact]
    public async Task A_later_tool_call_starts_the_time_again()
    {
        await Hanging();
        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(50));
        _s.Files.RunTool(A.FirstLaunchId, _s.Now);

        Assert.Equal(0, await SweepAfter(TimeSpan.FromMinutes(20)));
    }

    [Fact]
    public async Task A_loop_items_line_names_the_item()
    {
        var launch = NodeRunAddress.Of(_run, NodeId.From("draft"), 2).Launch();
        await Waiting(launch: launch);

        _ = await SweepAfter(TimeSpan.FromMinutes(61), launch);

        var note = _s.Views.Slice.Events.Payload<WorkflowNotifyPayload>(Assert.Single(Recorded)).Value;
        Assert.Equal(2, note.Item);
        Assert.StartsWith("Step draft (item 2) of nightly has waited since ", note.Title, StringComparison.Ordinal);
    }

    // why: a timer's or a continuation's launch has an id that no node run makes, so only the recorded item tells whose it is
    [Fact]
    public async Task A_loop_items_later_session_still_names_the_item()
    {
        await Waiting(launch: A.FirstLaunchId, loopItem: 3);

        _ = await SweepAfter(TimeSpan.FromMinutes(61));

        Assert.Equal(3, _s.Views.Slice.Events.Payload<WorkflowNotifyPayload>(Assert.Single(Recorded)).Value.Item);
    }

    [Fact]
    public async Task The_line_is_cleared_when_the_agent_goes_on()
    {
        await Waiting();
        _ = await SweepAfter(TimeSpan.FromMinutes(61));
        var line = Assert.Single(Recorded).Sequence;

        _s.Files.UseTool(A.FirstLaunchId);
        _ = await SweepAfter(TimeSpan.FromSeconds(10));
        _ = await SweepAfter(TimeSpan.FromSeconds(10));

        var cleared = _s.Views.Slice.Events.Payload<WorkflowNotesClearedPayload>(Assert.Single(Recorded, static e => e.Envelope.Type == EventTypes.WorkflowNotesCleared)).Value;
        Expect.Equal((_run, line), (cleared.Run, Assert.Single(cleared.Sequences!)));
    }

    [Fact]
    public async Task A_prompt_alone_does_not_clear_the_line()   // the 10 minute reminder is a prompt
    {
        await Waiting();
        _ = await SweepAfter(TimeSpan.FromMinutes(61));

        _s.Files.StartTurn(A.FirstLaunchId);
        _ = await SweepAfter(TimeSpan.FromSeconds(10));

        _ = Assert.Single(Recorded);
    }

    [Fact]
    public async Task A_line_whose_note_was_lost_is_found_again_and_still_cleared()   // Sindri died between the event and the launch's note
    {
        await Waiting();
        _ = await SweepAfter(TimeSpan.FromMinutes(61));
        var line = Assert.Single(Recorded).Sequence;
        _s.Files.MarkWaitingNoted(A.FirstLaunchId, sequence: null);

        _ = await SweepAfter(TimeSpan.FromSeconds(10));
        _s.Files.UseTool(A.FirstLaunchId);
        _ = await SweepAfter(TimeSpan.FromSeconds(10));

        var cleared = _s.Views.Slice.Events.Payload<WorkflowNotesClearedPayload>(Assert.Single(Recorded, static e => e.Envelope.Type == EventTypes.WorkflowNotesCleared)).Value;
        Expect.Equal((2, line), (Recorded.Count, Assert.Single(cleared.Sequences!)));
    }

    [Fact]
    public async Task A_second_wait_after_the_agent_went_on_gets_its_own_line()
    {
        await Waiting();
        _ = await SweepAfter(TimeSpan.FromMinutes(61));
        _s.Files.UseTool(A.FirstLaunchId);
        _ = await SweepAfter(TimeSpan.FromSeconds(10));

        _s.Files.Wait(A.FirstLaunchId, _s.Views.Slice.Clock.GetUtcNow());
        var second = await SweepAfter(TimeSpan.FromMinutes(61));

        Expect.Equal((1, 2), (second, Recorded.Count(static e => e.Envelope.Type == EventTypes.WorkflowNotify)));
    }

    [Fact]
    public async Task A_new_wait_that_began_between_two_sweeps_drops_the_old_line()
    {
        await Waiting();
        _ = await SweepAfter(TimeSpan.FromMinutes(61));
        var line = Assert.Single(Recorded).Sequence;

        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(2));
        _s.Files.UseTool(A.FirstLaunchId);
        _s.Files.Wait(A.FirstLaunchId, _s.Views.Slice.Clock.GetUtcNow());
        _ = await SweepAfter(TimeSpan.FromSeconds(8));

        var cleared = _s.Views.Slice.Events.Payload<WorkflowNotesClearedPayload>(Assert.Single(Recorded, static e => e.Envelope.Type == EventTypes.WorkflowNotesCleared)).Value;
        Assert.Equal(line, Assert.Single(cleared.Sequences!));
    }

    [Fact]
    public async Task A_limit_of_0_turns_it_off()
    {
        var profile = new SindriProfile(SindriProfile.CurrentSchemaVersion, "joi") { Workflow = new WorkflowSettings { WaitingNoticeMinutes = 0 } };
        _ = await _s.Views.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        await Waiting();

        Expect.Equal(0, await SweepAfter(TimeSpan.FromDays(1)));
        Expect.Equal(0, Recorded.Count);
    }

    [Fact]
    public async Task A_run_that_already_ended_gets_no_line()
    {
        await Waiting(WorkflowRunStatus.Cancelled);

        Expect.Equal(0, await SweepAfter(TimeSpan.FromMinutes(61)));
    }

    [Fact]
    public async Task After_a_restart_there_is_no_second_line_and_the_wait_still_starts_where_it_did()
    {
        await Waiting();
        var since = _s.Files.BackgroundSince(A.FirstLaunchId);
        _ = await SweepAfter(TimeSpan.FromMinutes(61));

        var liveness = new LaunchLiveness();
        liveness.Beat(A.FirstLaunchId, _s.Now);
        var again = await Sweeper(liveness).Sweep(Token);

        Expect.Equal((0, 1), (again, Recorded.Count));
        Expect.Equal(since, _s.Files.BackgroundSince(A.FirstLaunchId));
    }
}

using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launching;

/// <summary>A graph step that has to wait for the card's own agent asks the launcher for nothing and says why on its node (issue 6086).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentLaunchSeatTests
{
    private readonly SliceHarness _slice = new();

    [Fact]
    public async Task A_step_that_waits_for_the_cards_agent_starts_nothing_and_keeps_the_sentence()
    {
        _ = await _slice.HoldLease();
        var recorder = new AgentLaunchRecorder(_slice.Store, _slice.Held, _slice.Events, new LaunchLiveness(), _slice.Clock);
        var options = new AgentRuntimeOptions(TimeSpan.FromSeconds(5)) { SlotRetry = TimeSpan.FromMilliseconds(1), SlotSlice = TimeSpan.FromMilliseconds(3) };
        var waiting = new AgentLaunchWaiting(new Never(), options, recorder, new Taken());
        var request = A.LaunchRequest().WithLaunch(A.FirstLaunchId).Build() with
        {
            Node = new NodeRunAddress(WorkflowSlug.From("stage-in-review"), WorkflowRunId.Of(WorkflowSlug.From("stage-in-review"), 1, 1), NodeId.From("fix"), 0),
        };

        var result = await waiting.Launch(request, TestContext.Current.CancellationToken);

        Assert.Equal(CardWaits.Turn, AgentLaunched.StillWaiting(Assert.IsType<FailedLaunch>(result)).WaitText);
    }

    [Fact]
    public async Task A_launch_that_fails_frees_the_seat_it_took()
    {
        _ = await _slice.HoldLease();
        var recorder = new AgentLaunchRecorder(_slice.Store, _slice.Held, _slice.Events, new LaunchLiveness(), _slice.Clock);
        var seat = new Taken(waits: null);
        var launcher = new FakeLauncher();
        launcher.FailNextWith(SindriErrors.LaunchAgentMissing.With("no agent"));
        var waiting = new AgentLaunchWaiting(launcher, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)), recorder, seat);
        var request = Request();

        _ = await waiting.Launch(request, TestContext.Current.CancellationToken);

        Assert.Equal([request.Launch], seat.Released);
    }

    [Fact]
    public async Task A_step_that_waits_for_the_cards_agent_asks_again_within_seconds_not_when_a_slot_is_due()
    {
        _ = await _slice.HoldLease();
        var recorder = new AgentLaunchRecorder(_slice.Store, _slice.Held, _slice.Events, new LaunchLiveness(), _slice.Clock);
        var options = new AgentRuntimeOptions(TimeSpan.FromSeconds(5)) { SlotRetry = TimeSpan.FromHours(1), SlotSlice = TimeSpan.FromHours(3), SeatRetry = TimeSpan.FromMilliseconds(1) };
        var seat = new Taken { Times = 2 };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(10));

        var result = await new AgentLaunchWaiting(new FakeLauncher(), options, recorder, seat).Launch(Request(), limit.Token);

        Assert.IsNotType<FailedLaunch>(result);
    }

    [Fact]
    public async Task A_full_session_cap_is_still_asked_about_only_when_a_slot_is_due()
    {
        _ = await _slice.HoldLease();
        var recorder = new AgentLaunchRecorder(_slice.Store, _slice.Held, _slice.Events, new LaunchLiveness(), _slice.Clock);
        var options = new AgentRuntimeOptions(TimeSpan.FromSeconds(5)) { SlotRetry = TimeSpan.FromHours(1), SlotSlice = TimeSpan.FromHours(3), SeatRetry = TimeSpan.FromMilliseconds(1) };
        var launcher = new FakeLauncher();
        launcher.FailNextWith(SindriErrors.LaunchSessionWait.With("the session cap is full"));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromMilliseconds(500));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new AgentLaunchWaiting(launcher, options, recorder).Launch(Request(), limit.Token));
    }

    [Fact]
    public async Task A_card_wait_lasts_the_whole_slice_however_often_it_asks()
    {
        _ = await _slice.HoldLease();
        var recorder = new AgentLaunchRecorder(_slice.Store, _slice.Held, _slice.Events, new LaunchLiveness(), _slice.Clock);
        var options = new AgentRuntimeOptions(TimeSpan.FromSeconds(5)) { SlotRetry = TimeSpan.FromHours(1), SlotSlice = TimeSpan.FromMilliseconds(5), SeatRetry = TimeSpan.FromMilliseconds(1) };
        var claims = 0;
        var seat = new Taken { Claimed = () => claims++ };

        _ = await new AgentLaunchWaiting(new Never(), options, recorder, seat).Launch(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(6, claims);
    }

    [Fact]
    public async Task A_wait_that_is_cancelled_gives_the_seat_and_the_reason_up()
    {
        _ = await _slice.HoldLease();
        var recorder = new AgentLaunchRecorder(_slice.Store, _slice.Held, _slice.Events, new LaunchLiveness(), _slice.Clock);
        var seat = new Taken();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        seat.Claimed = cancelled.Cancel;
        var request = Request();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new AgentLaunchWaiting(new Never(), new AgentRuntimeOptions(TimeSpan.FromSeconds(5)), recorder, seat).Launch(request, cancelled.Token));

        Assert.Equal([request.Launch], seat.Released);
    }

    private static LaunchRequest Request() => A.LaunchRequest().WithLaunch(A.FirstLaunchId).Build() with
    {
        Node = new NodeRunAddress(WorkflowSlug.From("stage-in-review"), WorkflowRunId.Of(WorkflowSlug.From("stage-in-review"), 1, 1), NodeId.From("fix"), 0),
    };

    private sealed class Taken(string? waits = CardWaits.Turn) : ICardStepSeat
    {
        public List<LaunchId> Released { get; } = [];

        public int Times { get; set; } = int.MaxValue;

        public Action? Claimed { get; set; }

        public ValueTask<Result<string?>> ClaimHeld(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => Claim(run, step, cancellationToken);

        public void Release(LaunchId step) => Released.Add(step);

        public ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken)
        {
            Claimed?.Invoke();
            return ValueTask.FromResult(Results.Success(Times-- > 0 ? waits : null));
        }
    }

    private sealed class Never : ILauncher
    {
        public ValueTask<LaunchResult> Launch(LaunchRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Unit>> Stop(LaunchId launch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<LaunchProbed> Probe(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

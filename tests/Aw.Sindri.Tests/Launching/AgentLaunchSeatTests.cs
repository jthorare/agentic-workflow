using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Workflows;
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

    private static LaunchRequest Request() => A.LaunchRequest().WithLaunch(A.FirstLaunchId).Build() with
    {
        Node = new NodeRunAddress(WorkflowSlug.From("stage-in-review"), WorkflowRunId.Of(WorkflowSlug.From("stage-in-review"), 1, 1), NodeId.From("fix"), 0),
    };

    private sealed class Taken(string? waits = CardWaits.Turn) : ICardStepSeat
    {
        public List<LaunchId> Released { get; } = [];

        public ValueTask<Result<string?>> ClaimHeld(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => Claim(run, step, cancellationToken);

        public void Release(LaunchId step) => Released.Add(step);

        public ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(waits));
    }

    private sealed class Never : ILauncher
    {
        public ValueTask<LaunchResult> Launch(LaunchRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Unit>> Stop(LaunchId launch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<LaunchProbed> Probe(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Temporalio.Testing;

namespace Aw.Sindri.Tests.Launching;

/// <summary>The wait for a card's seat that a timer's resume holds (issue 6886).</summary>
[Lane(TestLane.Unit)]
public sealed class CardSeatActivitiesTests
{
    [Fact]
    public async Task A_cancelled_wait_gives_the_seat_and_the_reason_up()
    {
        var activity = new ActivityEnvironment();
        var seat = new Waits(activity.CancellationTokenSource.Cancel);
        var activities = new CardSeatActivities(seat, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)), new FakeLaunchFiles());
        var node = new AgentNodeRef(WorkflowRunId.Of(WorkflowSlug.From("stage-in-review"), 1, 1), NodeId.From("fix"), ItemIndex: 0);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => activity.RunAsync(() => activities.AwaitAsync(node, A.FirstLaunchId.Value)));

        Assert.Equal([A.FirstLaunchId], seat.Released);
    }

    private sealed class Waits(Action claimed) : ICardStepSeat
    {
        public List<LaunchId> Released { get; } = [];

        public ValueTask<Result<string?>> ClaimHeld(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => Claim(run, step, cancellationToken);

        public void Release(LaunchId step) => Released.Add(step);

        public ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken)
        {
            claimed();
            return ValueTask.FromResult(Results.Success<string?>(CardWaits.Turn));
        }
    }
}

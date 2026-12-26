using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;
using Temporalio.Activities;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A step that a timer wakes waits for its card's seat: the wait adds nothing to the run's history, and it goes on after a restart (issue 6086).</summary>
[Lane(TestLane.Integration)]
public sealed class GraphAgentTimerSeatTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_long_wait_for_the_seat_adds_no_history_and_the_step_starts_once_the_card_is_free_after_a_restart()
    {
        var runtime = new FakeAgentNodeRuntime { Timeout = TimeSpan.FromHours(1) };
        var card = new Card();
        var timers = new Timers(card);
        await using var rig = await GraphRig.StartAsync(runtime, options => options
            .AddAllActivities(timers)
            .AddAllActivities(new CardSeatActivities(card, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)) { SeatRetry = TimeSpan.FromMilliseconds(100) })));
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        var handle = rig.Client.GetWorkflowHandle(run.Value);
        await handle.SignalAsync("agent-timer", [new AgentTimerSignal(AgentNodeRig.Agent.Value, 0, "tmr_1", Fired: false)]);
        runtime.End(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 0));
        await handle.SignalAsync("agent-timer", [new AgentTimerSignal(AgentNodeRig.Agent.Value, 0, "tmr_1", Fired: true)]);
        await timers.Waited.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await Task.Delay(TimeSpan.FromSeconds(3), Token);

        var before = (await handle.FetchHistoryAsync()).Events.Count;
        await Task.Delay(TimeSpan.FromSeconds(12), Token);   // two rounds of a wait that costs history
        var after = (await handle.FetchHistoryAsync()).Events.Count;
        Assert.Equal(before, after);
        await rig.RestartWorker();
        await Task.Delay(TimeSpan.FromSeconds(3), Token);
        var started = timers.Started.Task.IsCompleted;
        card.Taken = false;

        await timers.Started.Task.WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.False(started);
    }

    private sealed class Card : ICardStepSeat
    {
        private volatile bool _taken = true;

        public bool Taken
        {
            get => _taken;
            set => _taken = value;
        }

        public ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Taken ? CardWaits.Turn : null));

        public ValueTask<Result<string?>> ClaimHeld(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => Claim(run, step, cancellationToken);

        public void Release(LaunchId step)
        {
        }
    }

    // the timer's resume, as far as the workflow sees it: it waits while the card is taken
    private sealed class Timers(Card card)
    {
        public TaskCompletionSource Waited { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        [Activity("PromptAgentTimer")]
        public Task<bool> Prompt(string timer, string launch)
        {
            _ = (card, timer, launch);
            return Task.FromResult(false);
        }

        [Activity("ResumeAgentTimer")]
        public Task<TimerResumed> Resume(AgentNodeRef node, string timer, string previousLaunch)
        {
            _ = previousLaunch;
            var launch = NodeRunAddress.Of(node.Run, node.Node, node.ItemIndex).FollowUp(WorkflowTimerId.From(timer)).Value;
            var taken = card.Taken;
            _ = (taken ? Waited : Started).TrySetResult();
            var launched = taken
                ? new AgentLaunched(Worktree: null, StartHead: null, Failure: null, Waiting: true, WaitText: CardWaits.Turn)
                : new AgentLaunched("/work/web/.claude/worktrees/wf-test", "0123abc", Failure: null);
            return Task.FromResult(new TimerResumed(launch, new AgentNodeLaunched(launched, Input: null, TimeSpan.FromHours(1))));
        }
    }
}

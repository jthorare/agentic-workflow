using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing.Launch;
using Temporalio.Activities;
using Temporalio.Client;
using Temporalio.Testing;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A step that a timer wakes waits for its card's seat: the wait adds nothing to the run's history, and it goes on after a restart (issue 6086).</summary>
[Lane(TestLane.Integration)]
public sealed class GraphAgentTimerSeatTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_long_wait_for_the_seat_adds_no_history_and_the_step_starts_once_the_card_is_free_after_a_restart()
    {
        var card = new Card();
        var timers = new Timers(card);
        var rig = await Start(card, timers);
        await using var disposal = new Disposal(rig, card);
        var handle = await Park(rig, timers);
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

    [Fact]
    public async Task A_takeover_ends_the_wait_and_the_step_starts_only_after_the_handback()
    {
        var card = new Card();
        var timers = new Timers(card);
        var rig = await Start(card, timers);
        await using var disposal = new Disposal(rig, card);
        var handle = await Park(rig, timers);
        var run = WorkflowRunId.From(handle.Id);

        _ = (await rig.Control.Takeover(run, AgentNodeRig.Agent, itemIndex: 0, Token).AsTask().WaitAsync(_patience, Token)).Value;
        await Task.Delay(TimeSpan.FromSeconds(3), Token);
        card.Taken = false;
        await Task.Delay(TimeSpan.FromSeconds(3), Token);
        var started = timers.Started.Task.IsCompleted;
        _ = (await rig.Control.Handback(run, AgentNodeRig.Agent, itemIndex: 0, Token).AsTask().WaitAsync(_patience, Token)).Value;

        await timers.Started.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.False(started);
    }

    [Fact]
    public async Task A_taken_over_step_gets_no_seat_while_the_cancel_of_its_wait_is_on_its_way()
    {
        var card = new Card { Taken = false };
        var files = new FakeLaunchFiles();
        var launch = LaunchId.From("LCH-" + new string('7', 32));
        files.MarkTakenOver(launch, taken: true);
        var activities = new CardSeatActivities(card, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)) { SeatRetry = TimeSpan.FromMilliseconds(50) }, files);
        var activity = new ActivityEnvironment();
        var waiting = activity.RunAsync(() => activities.AwaitAsync(new AgentNodeRef(WorkflowRunId.From("nightly@1:1"), AgentNodeRig.Agent, ItemIndex: 0), launch.Value));
        await Task.Delay(TimeSpan.FromSeconds(1), Token);

        var seated = waiting.IsCompleted;
        activity.Cancel();
        _ = await Record.ExceptionAsync(() => waiting);

        Assert.False(seated);
        Assert.Equal(launch, card.Released);
    }

    // why: a failed assertion leaves the card taken, and a stuck stop of the worker must fail the test and not hang it
    private sealed class Disposal(GraphRig rig, Card card) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            card.Taken = false;
            await rig.DisposeAsync().AsTask().WaitAsync(_patience, CancellationToken.None);
        }
    }

    private static async Task<GraphRig> Start(Card card, Timers timers)
    {
        var runtime = new FakeAgentNodeRuntime { Timeout = TimeSpan.FromHours(1) };
        var rig = await GraphRig.StartAsync(runtime, options =>
        {
            options.MaxCachedWorkflows = 0;   // why: the test server never times out a task left on a stopped worker's sticky queue
            _ = options.AddAllActivities(timers)
                .AddAllActivities(new CardSeatActivities(card, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)) { SeatRetry = TimeSpan.FromMilliseconds(100) }, new FakeLaunchFiles()));
        });
        timers.Runtime = runtime;
        return rig;
    }

    // the node's session ends with a timer armed, the timer fires, and its resume waits for the card
    private static async Task<WorkflowHandle> Park(GraphRig rig, Timers timers)
    {
        var runtime = timers.Runtime!;
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        var handle = rig.Client.GetWorkflowHandle(run.Value);
        await handle.SignalAsync("agent-timer", [new AgentTimerSignal(AgentNodeRig.Agent.Value, 0, "tmr_1", Fired: false)]);
        runtime.End(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 0));
        await handle.SignalAsync("agent-timer", [new AgentTimerSignal(AgentNodeRig.Agent.Value, 0, "tmr_1", Fired: true)]);
        await timers.Waited.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        return handle;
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

        public LaunchId? Released { get; private set; }

        public void Release(LaunchId step) => Released = step;
    }

    // the timer's resume, as far as the workflow sees it: it waits while the card is taken
    private sealed class Timers(Card card)
    {
        public FakeAgentNodeRuntime? Runtime { get; set; }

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

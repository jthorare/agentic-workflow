using System.Collections.Concurrent;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing.Skills;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// What the agent-node activities do, scripted by the test (PR 7): the launch answers with a worktree, the watch waits until the test ends the session (heartbeating, so a workflow cancel reaches it),
/// recovery and close answer what the test set. Everything that was asked is recorded.
/// </summary>
internal sealed class FakeAgentNodeRuntime : IAgentNodeRuntime
{
    private readonly TaskCompletionSource<AgentSessionState> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _watching = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentQueue<AgentNodeRef> _launches = new();
    private readonly ConcurrentQueue<AgentCloseRun> _closes = new();
    private readonly ConcurrentQueue<bool> _holds = new();
    private readonly TaskCompletionSource _launching = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentQueue<string> _order = new();
    private readonly TaskCompletionSource<SkillNodeEnded> _skillEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentQueue<SkillWatch> _skillWatches = new();
    private readonly TaskCompletionSource<AgentSessionState> _continuationEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _continuationWatching = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentQueue<PrPublication> _checks = new();
    private volatile PrPublicationState _head = new("0123abc", Holds: false);
    private int _asked;
    private volatile NodeSessionAsk? _ask;

    /// <summary>The timeout the launch reports; the real one comes from the node's config, whose smallest value is a minute.</summary>
    /// <summary>What the step's jobs waited for a build slot.</summary>
    public TimeSpan SlotWait { get; set; }

    private int _slotAsks;

    /// <summary>How often the workflow asked for it.</summary>
    public int SlotAsks => Volatile.Read(ref _slotAsks);

    public Task<TimeSpan> SlotWaited(AgentSlotWait ask, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _slotAsks);
        return Task.FromResult(SlotWait);
    }

    private int _downAsks;

    /// <summary>How long Sindri was stopped while the session worked, as the ledger would say it.</summary>
    public TimeSpan DownFor { get; init; }

    /// <summary>How often the workflow asked for it.</summary>
    public int DownAsks => Volatile.Read(ref _downAsks);

    public Task<TimeSpan> Down(AgentDownAsk ask, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _downAsks);
        return Task.FromResult(DownFor);
    }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>How many launch calls answer "the session cap is full, ask again" before one starts (#3151).</summary>
    public int SlotWaits { get; init; }

    /// <summary>How often an ask call reads the ask; short, so a test does not wait 2 s (#3151).</summary>
    public TimeSpan AskEvery { get; init; } = TimeSpan.FromMilliseconds(200);

    /// <summary>How long one ask call runs with nothing new before it hands back (#3151); the real default is 10 minutes.</summary>
    public TimeSpan AskCap { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Why the continuation on another agent fails to launch, or null for one that starts.</summary>
    public AgentLaunchFailure? ContinuationFailure { get; init; }

    /// <summary>Completes when the continuation's watch has started.</summary>
    public Task ContinuationWatching => _continuationWatching.Task;

    /// <summary>Ends the continuation's session as the watch reports it.</summary>
    /// <param name="state">How it ended.</param>
    public void EndContinuation(AgentSessionState state) => _continuationEnded.TrySetResult(state);

    /// <summary>Makes the session wait on a permission prompt for <paramref name="tool"/>, or stop waiting (null) (#3151).</summary>
    /// <param name="tool">The tool, or null for no ask.</param>
    public void SetAsk(string? tool) => _ask = tool is null ? null : new NodeSessionAsk(tool, new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero));

    /// <summary>How many times the workflow asked about the permission prompt (#3151).</summary>
    public int AskCalls => Volatile.Read(ref _asked);

    /// <summary>The interpolated config the launch reports as the node's input.</summary>
    public string Input { get; init; } = """{"repo":"web"}""";

    /// <summary>Why the launch fails, or null for a launch that starts.</summary>
    public AgentLaunchFailure? Failure { get; init; }

    /// <summary>What recovery answers; nothing by default.</summary>
    public AgentNodeRecovered Recovered { get; set; } = new(Outputs: null, Reason: null);

    /// <summary>When set, a launch starts, signals <see cref="Launching"/> and waits for this gate before it returns, so a test can cancel while the launch is open.</summary>
    public TaskCompletionSource? LaunchGate { get; init; }

    /// <summary>When set, every launch attempt throws this after signalling <see cref="Launching"/>, like a store error in the real launch.</summary>
    public Exception? LaunchThrows { get; init; }

    /// <summary>Completes when a launch has started (before it waits on <see cref="LaunchGate"/>).</summary>
    public Task Launching => _launching.Task;

    /// <summary>The order of launch returns and closes: "launch-returned", then "close".</summary>
    public IReadOnlyList<string> Order => [.. _order];

    /// <summary>Completes when the node's watch has started.</summary>
    public Task Watching => _watching.Task;

    /// <summary>The launches asked for.</summary>
    public IReadOnlyList<AgentNodeRef> Launches => [.. _launches];

    /// <summary>The closes asked for.</summary>
    public IReadOnlyList<AgentCloseRun> Closes => [.. _closes];

    /// <summary>The marks the idle sweep was told: true for a takeover, false for a handback.</summary>
    public IReadOnlyList<bool> Holds => [.. _holds];

    /// <summary>The simulated launch output of an agent-free test run.</summary>
    public string? AgentStandIn { get; init; }

    /// <summary>A 'run_skill' test run's stand-in output and its branches, answered instead of a launch (#4915); null launches a session.</summary>
    public (string Output, IReadOnlyList<string> Taken)? SkillStandIn { get; init; }

    /// <summary>The PR a 'run_skill' launch says its fix has to reach; null as for every skill but address-review.</summary>
    public PrPublication? Publication { get; init; }

    public SkillBlockManifest SkillBlock { get; init; } = SkillFixtures.Review;

    /// <summary>The saved branch a continued skill step runs on; null for a step that starts its own.</summary>
    public string? SkillBranch { get; init; }

    /// <summary>The commit the close reads from the worktree; the launch starts at '0123abc'.</summary>
    public string Commit { get; init; } = "def4567";

    /// <summary>The PR head on origin, and whether it holds the fix; a test moves it.</summary>
    public PrPublicationState Head
    {
        get => _head;
        set => _head = value;
    }

    /// <summary>Makes the wait return at once, as it does when its cap passed.</summary>
    public bool GivesUp { get; init; }

    /// <summary>The publication checks asked for.</summary>
    public IReadOnlyList<PrPublication> Checks => [.. _checks];

    public Task<PrPublicationState> CheckPublication(PrPublication publication, CancellationToken cancellationToken)
    {
        _checks.Enqueue(publication);
        return Task.FromResult(_head);
    }

    public async Task<PrPublicationState> AwaitPublication(PrPublication publication, Action heartbeat, CancellationToken cancellationToken)
    {
        while (!GivesUp && !_head.Settled())
        {
            cancellationToken.ThrowIfCancellationRequested();
            heartbeat();
            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken).ConfigureAwait(false);
        }

        return _head;
    }

    /// <summary>The skill watches the workflow started (#4915).</summary>
    public IReadOnlyList<SkillWatch> SkillWatches => [.. _skillWatches];

    /// <summary>Ends a 'run_skill' session's watch as the result read reports it (#4915).</summary>
    /// <param name="ended">The outcome, outputs or failure.</param>
    public void EndSkill(SkillNodeEnded ended) => _skillEnded.TrySetResult(ended);

    /// <summary>Ends the session as the watch reports it.</summary>
    /// <param name="state">How it ended.</param>
    public void End(AgentSessionState state) => _ended.TrySetResult(state);

    public async Task<AgentNodeLaunched> Launch(AgentNodeRef node, CancellationToken cancellationToken)
    {
        if (AgentStandIn is { } output)
        {
            return new AgentNodeLaunched(new AgentLaunched(Worktree: null, StartHead: null, Failure: null), Input, Timeout, TestOutput: output);
        }

        _launches.Enqueue(node);
        _ = _launching.TrySetResult();
        if (LaunchThrows is { } thrown)
        {
            throw thrown;
        }

        if (LaunchGate is { } gate)
        {
            await gate.Task.ConfigureAwait(false);   // why: deliberately ignores the token, like a real launch in the middle of making a worktree
        }

        if (_launches.Count <= SlotWaits)
        {
            return new AgentNodeLaunched(new AgentLaunched(Worktree: null, StartHead: null, Failure: null, Waiting: true), Input: null, Timeout);
        }

        _order.Enqueue("launch-returned");
        if (node.Pivot)
        {
            var continued = ContinuationFailure is { } refused
                ? new AgentLaunched(Worktree: null, StartHead: null, refused)
                : new AgentLaunched("/work/web/.claude/worktrees/wf-test", "4567abc", Failure: null, Agent: "codex", RunDirectory: "/home/nodes/next");
            return new AgentNodeLaunched(continued, Input, Timeout, AskEvery, AskCap);
        }

        var launched = Failure is { } failure
            ? new AgentLaunched(Worktree: null, StartHead: null, failure)
            : new AgentLaunched("/work/web/.claude/worktrees/wf-test", "0123abc", Failure: null, Agent: "claude-code", RunDirectory: "/home/nodes/run");
        return new AgentNodeLaunched(launched, Input, Timeout, AskEvery, AskCap);
    }

    public async Task<AgentSessionState> Watch(LaunchId launch, Action heartbeat, CancellationToken cancellationToken)
    {
        var continuation = _launches.Any(n => n.Pivot && NodeRunAddress.Of(n.Run, n.Node, n.ItemIndex).PivotLaunch() == launch);
        var ended = continuation ? _continuationEnded : _ended;
        _ = (continuation ? _continuationWatching : _watching).TrySetResult();
        while (!ended.Task.IsCompleted)
        {
            // why: a cancelled Task.Delay completes at once and WhenAny doesn't throw, so without this a cancelled watch spins on heartbeat() for ever
            cancellationToken.ThrowIfCancellationRequested();
            heartbeat();
            _ = await Task.WhenAny(ended.Task, Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken)).ConfigureAwait(false);
        }

        return await ended.Task.ConfigureAwait(false);
    }

    /// <summary>When set, recovery runs this (such as the real one over a real folder) in place of answering <see cref="Recovered"/>.</summary>
    public Func<AgentNodeRecover, CancellationToken, Task<AgentNodeRecovered>>? RecoverWith { get; set; }

    private int _recovers;

    /// <summary>How often the workflow asked for a recovery.</summary>
    public int Recovers => Volatile.Read(ref _recovers);

    public Task<AgentNodeRecovered> Recover(AgentNodeRecover recover, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _recovers);
        return RecoverWith is { } real ? real(recover, cancellationToken) : Task.FromResult(Recovered);
    }

    public Task<AgentNodeClosed> Close(AgentCloseRun run, CancellationToken cancellationToken)
    {
        _closes.Enqueue(run);
        _order.Enqueue("close");
        return Task.FromResult(new AgentNodeClosed(Tokens: 100, EmptyDiff: false, Commit: Commit, AgentSession: "agent-session-1"));
    }

    public async Task<NodeSessionAsk?> WatchAsking(AgentNodeAskWatch watch, Action heartbeat, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _asked);
        for (var waited = TimeSpan.Zero; waited < watch.Cap; waited += watch.ReadEvery)
        {
            heartbeat();
            if (!Equals(_ask, watch.Seen))
            {
                return _ask;
            }

            await Task.Delay(watch.ReadEvery, cancellationToken).ConfigureAwait(false);
        }

        return watch.Seen;
    }

    public Task Hold(AgentNodeHeld held, CancellationToken cancellationToken)
    {
        _holds.Enqueue(held.Held);
        return Task.CompletedTask;
    }

    public async Task<SkillNodeLaunched> LaunchSkill(AgentNodeRef node, CancellationToken cancellationToken)
    {
        if (SkillStandIn is { } stand)
        {
            _launches.Enqueue(node);
            return new SkillNodeLaunched(new AgentNodeLaunched(new AgentLaunched(Worktree: null, StartHead: null, Failure: null), Input, Timeout), Watch: null, stand.Output, stand.Taken);
        }

        var started = await Launch(node, cancellationToken).ConfigureAwait(false);
        var watch = started.Launched.Failure is null && !started.Launched.Waiting
            ? new SkillWatch(NodeRunAddress.Of(node.Run, node.Node, node.ItemIndex).Launch().Value, ItemId.From("ITM-" + new string('c', 32)), "review", SkillBlock, "/home/nodes/run", DateTimeOffset.UnixEpoch)
            : null;
        return new SkillNodeLaunched(started with { Branch = SkillBranch }, watch, Publication: watch is null ? null : Publication);
    }

    public async Task<SkillNodeEnded> WatchSkill(SkillWatch watch, Action heartbeat, CancellationToken cancellationToken)
    {
        _skillWatches.Enqueue(watch);
        _ = _watching.TrySetResult();
        while (!_skillEnded.Task.IsCompleted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            heartbeat();
            _ = await Task.WhenAny(_skillEnded.Task, Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken)).ConfigureAwait(false);
        }

        return await _skillEnded.Task.ConfigureAwait(false);
    }
}

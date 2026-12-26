using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Core.Workflow.Ids;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>The idle sweep and a card's message (issue 6030): an agent that was just given a message, is being given one or has one kept for it is not ended as idle; one that is really idle still is.</summary>
[Lane(TestLane.Unit)]
public sealed class IdleSessionsWakeTests
{
    private static readonly InstanceAddress _step = InstanceAddress.From("ITM-1/step/1");
    private readonly SessionHarness _s = new();
    private readonly FakeHostedSessions _hosted = new();
    private readonly FakeSessionNudges _nudges = new();
    private readonly Messages _messages = new();
    private readonly InstanceReads _instances = new();

    private sealed class Messages : ISessionMessages
    {
        public DateTimeOffset? Delivered { get; set; }

        public bool Waits { get; set; }

        public DateTimeOffset? DeliveredAt(LaunchId launch) => Delivered;

        public Action? OnWaiting { get; set; }

        public ValueTask<bool> Waiting(LaunchId launch, CancellationToken cancellationToken)
        {
            OnWaiting?.Invoke();
            return ValueTask.FromResult(Waits);
        }
    }

    /// <summary>The usage reader: the end of a session asks it for the final tokens, after the sweep's decision.</summary>
    private sealed class TokenReads(Action onRead) : ILaunchUsage
    {
        public ValueTask<IReadOnlyList<ModelTokens>?> OfSession(AgentId target, SessionId session, CancellationToken cancellationToken)
        {
            onRead();
            return ValueTask.FromResult<IReadOnlyList<ModelTokens>?>(null);
        }
    }

    /// <summary>The Step's instance, read between the sweep's decision and its end; <see cref="OnRead"/> runs then.</summary>
    private sealed class InstanceReads : IInstanceReader
    {
        public Action? OnRead { get; set; }

        public ValueTask<Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken)
        {
            OnRead?.Invoke();
            var recipe = new RecipeVersion(RecipeId.From("workflow.step"), 1, RecipeHash.From("sha256:" + new string('a', 64)));
            return ValueTask.FromResult<Result<InstanceView>>(new InstanceView(address, recipe, "produce", KnownInstants.Epoch) { Id = WorkflowInstanceId.Of(address) });
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IdleSessions Sweeper() => new(_s.Liveness, _s.Events(), _s.Views.Slice.Clock, _hosted, _nudges, new IdleReads(_s.Files, new InMemorySessionSnapshot(), messages: _messages),
        new StepTakeovers(new LaunchViews(_s.Views.Views), _instances));

    // the agent's turn ended and nothing took the turn-ended mark away
    private async Task TurnEnded()
    {
        await _s.Started(instance: _step);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
    }

    private async Task<int> SweepAfter(int seconds)
    {
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(seconds));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        return await Sweeper().Sweep(Token);
    }

    [Fact]
    public async Task A_message_typed_in_just_before_the_limit_starts_the_idle_time_over()
    {
        await TurnEnded();
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(118));
        _messages.Delivered = _s.Now;   // the prompt hook has not taken the turn-ended mark away yet

        Expect.Equal(0, await SweepAfter(3));
        Expect.Equal(0, await SweepAfter(116));
        Expect.Equal(1, await SweepAfter(1));   // an agent that never took the message up is idle again 120 s after it
    }

    [Fact]
    public async Task A_message_typed_in_between_the_decision_and_the_end_keeps_the_agent()
    {
        await TurnEnded();
        _instances.OnRead = () => _messages.Delivered = _s.Now;

        Expect.Equal(0, await SweepAfter(121));
        Expect.Equal(0, _s.Views.Slice.Store.Events.Count);
    }

    [Fact]
    public async Task A_message_typed_in_while_the_end_reads_the_final_tokens_keeps_the_agent()
    {
        await TurnEnded();
        await _s.Views.Reported(SessionId.From("11111111-2222-3333-4444-555555555555"));
        var read = false;
        _s.Usage = new TokenReads(() =>
        {
            read = true;
            _messages.Delivered = _s.Now;
        });

        Expect.Equal(0, await SweepAfter(121));
        Assert.True(read);
        Expect.Equal(0, _s.Views.Slice.Store.Events.Count);
    }

    [Fact]
    public async Task A_message_that_leaves_the_queue_while_the_sweep_looks_again_keeps_the_agent()
    {
        await TurnEnded();
        _messages.OnWaiting = () => _messages.Delivered = _s.Now;   // it was typed in and settled just before the queue was read

        Expect.Equal(0, await SweepAfter(121));
    }

    [Fact]
    public async Task A_kept_message_that_waits_for_the_agent_keeps_it_until_it_is_gone()
    {
        await TurnEnded();
        _messages.Waits = true;
        Expect.Equal(0, await SweepAfter(121));

        _messages.Waits = false;
        Expect.Equal(1, await SweepAfter(10));
    }

    [Fact]
    public async Task An_agent_something_types_into_at_the_end_is_not_ended()
    {
        await TurnEnded();
        _nudges.Typing = true;

        Expect.Equal(0, await SweepAfter(121));
    }

    [Fact]
    public async Task An_agent_that_is_really_idle_still_ends()
    {
        await TurnEnded();

        Expect.Equal(0, await SweepAfter(119));
        Expect.Equal(1, await SweepAfter(1));
        Expect.Equal(A.FirstLaunchId, Assert.Single(_hosted.Forgotten));
    }

    // issue 6086: a card's first agent is an open with no Step and no run; ended as idle it could not come back (issue 6752)
    [Fact]
    public async Task A_started_agent_nobody_types_to_is_not_ended_while_its_terminal_is_open()
    {
        await _s.Started(mode: LaunchMode.Open);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);

        Expect.Equal(0, await SweepAfter(121));
        Expect.Equal(0, await SweepAfter(3600));
        Expect.Equal(0, _nudges.Sent.Count);
    }

    [Fact]
    public void The_rule_leaves_a_session_alone_for_IdleAfter_from_a_delivery()
    {
        var t0 = KnownInstants.Epoch;
        IdleAction At(TimeSpan sinceDelivery) => IdleRules.Decide(
            new IdleInputs(t0 + TimeSpan.FromMinutes(30) + sinceDelivery, TurnEnded: t0, TurnFailed: null, SnapshotIdleSince: null, ToolRunning: false, Nudged: null) { Delivered = t0 + TimeSpan.FromMinutes(30) },
            LaunchRules.StalledAfter);

        Expect.Equal(IdleAction.None, At(LaunchRules.IdleAfter - TimeSpan.FromSeconds(1)));
        Expect.Equal(IdleAction.End, At(LaunchRules.IdleAfter));
    }
}

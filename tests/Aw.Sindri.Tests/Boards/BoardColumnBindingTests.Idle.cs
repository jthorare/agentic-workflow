using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.GetNeedsYou;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

// an agent that goes idle without an outcome for its column's skill: one reminder, then the card asks the person
public sealed partial class BoardColumnBindingTests
{
    public enum Turn
    {
        Ended,
        Failed,
        LeftWorkRunning,
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(Turn.Ended, true, 120, "has no outcome yet")]
    [InlineData(Turn.Ended, false, 120, "has no outcome yet")]   // a card's first agent, which no wake resumed
    [InlineData(Turn.Failed, true, 120, "failed with an error")]
    [InlineData(Turn.LeftWorkRunning, true, 600, "If you are waiting for it, do nothing")]
    public async Task An_idle_agent_is_reminded_once_to_report_its_columns_skill(Turn turn, bool woken, int after, string says)
    {
        var idle = await Idle.Start(woken);
        idle.Over(turn);

        await idle.SweepAfter(TimeSpan.FromSeconds(after - 1));
        Assert.Empty(idle.Nudges.Sent);
        await idle.SweepAfter(TimeSpan.FromSeconds(1));
        await idle.SweepAfter(TimeSpan.FromMinutes(5));

        var (launch, text) = Assert.Single(idle.Nudges.Sent);
        Assert.Equal(_agent, launch);
        Assert.Contains(says, text, StringComparison.Ordinal);
        Assert.EndsWith("call board_card_finish with skill rootCause and outcome done, blocked or needs-answer.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("sindri workflow complete", text, StringComparison.Ordinal);
        Assert.Empty(await idle.NeedsYou());
        Assert.Empty(idle.Launcher.Stops);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(Turn.Ended, true)]
    [InlineData(Turn.Ended, false)]
    [InlineData(Turn.Failed, true)]
    public async Task An_agent_that_stays_idle_after_the_reminder_puts_its_card_on_needs_you_once(Turn turn, bool woken)
    {
        var idle = await Idle.Start(woken);
        idle.Over(turn);
        await idle.SweepAfter(TimeSpan.FromMinutes(2));

        await idle.SweepAfter(TimeSpan.FromMinutes(9));
        Assert.Empty(await idle.NeedsYou());
        await idle.SweepAfter(TimeSpan.FromMinutes(1));
        await idle.SweepAfter(TimeSpan.FromMinutes(20));

        Assert.StartsWith("rootCause has no outcome", Assert.Single(await idle.NeedsYou()), StringComparison.Ordinal);
        _ = Assert.Single(idle.Rig.Harness.Boards.Slice.Store.Events, static e => string.Equals(e.Envelope.Type, EventTypes.BoardBindingSettled, StringComparison.Ordinal));
        _ = Assert.Single(idle.Nudges.Sent);
        Assert.Equal(woken ? [_agent] : [], idle.Launcher.Stops.Distinct());   // only a woken session is Sindri's to end, and only after the card was told
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_late_word_of_the_agent_takes_the_card_off_needs_you()
    {
        var idle = await Idle.Start(woken: false);
        idle.Over(Turn.Ended);
        await idle.SweepAfter(TimeSpan.FromMinutes(2));
        await idle.SweepAfter(TimeSpan.FromMinutes(10));
        _ = Assert.Single(await idle.NeedsYou());

        var done = await Finisher(idle.Rig, idle.Card, _agent)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));
        await idle.Rig.CatchUp();

        Assert.Equal("1 of 2: rootCause - done", done.Value.Line);
        Assert.Empty(await idle.NeedsYou());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_that_reported_is_not_reminded_and_ends_as_idle_as_before()
    {
        var idle = await Idle.Start(woken: true, _two[0]);
        _ = (await Finisher(idle.Rig, idle.Card, _agent)(new FinishColumnSkillRequest("rootCause", ColumnReport.Blocked))).Value;
        idle.Over(Turn.Ended);

        await idle.SweepAfter(TimeSpan.FromMinutes(2));

        Assert.Empty(idle.Nudges.Sent);
        Assert.Equal([_agent], idle.Launcher.Stops);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_card_that_left_the_column_or_is_hands_off_asks_for_nothing(bool moved)
    {
        var idle = await Idle.Start(woken: true);
        if (moved)
        {
            await HumanMove(idle.Rig, idle.Card, "Drafts");
        }
        else
        {
            _ = (await idle.Rig.Cards.SetHandsOff(new BoardCardFlagging(idle.Card, HandsOff: true), Token)).Value;
        }

        idle.Over(Turn.Ended);
        await idle.SweepAfter(TimeSpan.FromMinutes(2));
        await idle.SweepAfter(TimeSpan.FromMinutes(10));

        Assert.Empty(idle.Nudges.Sent);
        Assert.Empty(await idle.NeedsYou());
        Assert.Contains(_agent, idle.Launcher.Stops);
    }

    // why: the same session runs the next skill, and the reminder about the first one must not use up its own
    [Fact, Trait("Lane", "unit")]
    public async Task The_next_skill_of_the_same_session_gets_its_own_reminder()
    {
        var idle = await Idle.Start(woken: false);
        idle.Over(Turn.Ended);
        await idle.SweepAfter(TimeSpan.FromMinutes(2));
        idle.Files.StartTurn(_agent);
        _ = (await Finisher(idle.Rig, idle.Card, _agent)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done))).Value;
        idle.Rig.Harness.Boards.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        await idle.LineArrived();
        idle.Over(Turn.Ended);

        await idle.SweepAfter(TimeSpan.FromMinutes(2));

        Assert.Equal(2, idle.Nudges.Sent.Count);
        Assert.Contains("skill review and outcome", idle.Nudges.Sent[1].Text, StringComparison.Ordinal);
        Assert.Empty(await idle.NeedsYou());
    }

    // why: a person may be about to type there, and a limit refuses every prompt; the card still must not stall in silence
    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nothing_is_typed_into_an_open_terminal_or_at_a_usage_limit_but_the_card_still_asks(bool open)
    {
        var idle = await Idle.Start(woken: true);
        if (open)
        {
            await idle.OpenTerminal();
            idle.Over(Turn.Ended);
        }
        else
        {
            idle.Over(Turn.Failed);
            idle.Files.HitLimit(_agent, idle.Rig.Clock.GetUtcNow());
        }

        await idle.SweepAfter(TimeSpan.FromMinutes(2));
        await idle.SweepAfter(TimeSpan.FromMinutes(10));

        Assert.Empty(idle.Nudges.Sent);
        _ = Assert.Single(await idle.NeedsYou());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_with_a_tool_call_running_is_left_alone()
    {
        var idle = await Idle.Start(woken: true);
        idle.Over(Turn.Ended);
        idle.Files.SetToolRunning(_agent, running: true);

        await idle.SweepAfter(TimeSpan.FromMinutes(30));

        Assert.Empty(idle.Nudges.Sent);
        Assert.Empty(await idle.NeedsYou());
        Assert.Empty(idle.Launcher.Stops);
    }

    // a card in a column of two skills whose first line went to _agent, and the two idle sweeps as the host runs them
    private sealed class Idle
    {
        private readonly LaunchLiveness _liveness = new();
        private readonly NoWakes _wakes = new();
        private readonly FakeSessionHost _host = new();

        private Idle(Rig rig, BoardCardId card)
        {
            Rig = rig;
            Card = card;
        }

        internal Rig Rig { get; }

        internal BoardCardId Card { get; }

        internal FakeLaunchFiles Files { get; } = new();

        internal FakeSessionNudges Nudges { get; } = new();

        internal FakeLauncher Launcher { get; } = new();

        private SliceHarness Slice => Rig.Harness.Boards.Slice;

        private ViewsHarness Views => Rig.Harness.Boards.Views;

        internal static async Task<Idle> Start(bool woken, params BoardColumnSkill[] skills)
        {
            var (rig, card) = await Sent(skills.Length == 0 ? _two : skills);
            var idle = new Idle(rig, card);
            await idle.LineArrived();
            var resumes = woken ? LaunchId.From("LCH-" + new string('e', 32)) : (LaunchId?)null;
            var mode = woken ? LaunchMode.Resume : LaunchMode.Open;
            await idle.Record(EventTypes.ItemOpenRequested, new ItemOpenRequested(_agent, A.FirstItemId, mode, LaunchFolds.ClaudeCode, "click") { Resumes = resumes });
            await idle.Record(EventTypes.LaunchStarted, new LaunchStarted(_agent, A.FirstItemId, mode, LaunchFolds.ClaudeCode, SessionId: null, "sindri",
                new LaunchViewer("warp", "Warp", ViewerOutcomeKind.Opened, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:abc"));
            await rig.CatchUp();
            idle.Files.Open(_agent);
            idle._liveness.Beat(_agent, rig.Clock.GetUtcNow());
            return idle;
        }

        // the card's current line was typed into the agent's session just now
        internal async Task LineArrived()
        {
            await Rig.CatchUp();
            var run = (await Rig.Harness.Detail(Card)).Card.ColumnRun!;   // why: Sent put a skill on the card
            _wakes.Lines.Add(Delivered(Card, run.Request, _agent) with { Typed = Rig.Clock.GetUtcNow() });
        }

        internal void Over(Turn turn)
        {
            var now = Rig.Clock.GetUtcNow();
            if (turn == Turn.Failed)
            {
                Files.FailTurn(_agent, now);
                return;
            }

            Files.SetBackgroundRunning(_agent, turn == Turn.LeftWorkRunning);
            Files.EndTurn(_agent, now);
        }

        internal async Task OpenTerminal()
        {
            var session = new HostSession(LaunchSessionName.For(_agent), "/", ["claude"], new Dictionary<string, string>(StringComparer.Ordinal));
            _host.AttachClient((await _host.Start(session, TimeSpan.FromSeconds(1), Token)).Value);
        }

        internal async Task SweepAfter(TimeSpan wait)
        {
            await Rig.CatchUp();
            Slice.Clock.Advance(wait);
            _liveness.Beat(_agent, Rig.Clock.GetUtcNow());
            var skills = new UnreportedColumnSkills(Rig.Bindings, _wakes, Rig.Cards, Rig.Gate, new CardHistoryEntries());
            var reads = new IdleReads(Files, new InMemorySessionSnapshot());
            var launches = new LaunchViews(Views.Views);
            var takeovers = new StepTakeovers(launches, new NoSteps(), Files, _host, Launcher, skills: skills);
            var ids = new ReportedIdAdmission(launches, new AgentCatalog([AgentEntries.ClaudeCode]), new NoUsage());
            var events = new LaunchSessionEvents(Files, _liveness, ids, Slice.Held, Slice.Store, Slice.Events, Slice.Clock);
            _ = await new IdleCardAgents(_liveness, Slice.Clock, Nudges, reads, takeovers, skills).Sweep(Token);
            await Rig.CatchUp();
            _ = await new IdleSessions(_liveness, events, Slice.Clock, new FakeHostedSessions(), Nudges, reads, takeovers).Sweep(Token);
            await Rig.CatchUp();
        }

        internal async Task<IReadOnlyList<string?>> NeedsYou() =>
            [.. (await StoppedCardRows.Read(Views.Views, new PassThroughScrubber(), Token)).Select(static r => r.Reason)];

        private async Task Record<TPayload>(string type, TPayload payload) =>
            _ = (await Slice.Store.Append(Slice.Events.Entry(type, payload, "idle:" + type, A.FirstItemId.Value), Slice.Held.Current!, Token)).Value;   // why: the rig holds the lease
    }

    private sealed class NoSteps : IInstanceReader
    {
        public ValueTask<Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("no step here");
    }

    private sealed class NoUsage : ILaunchUsage
    {
        public ValueTask<IReadOnlyList<ModelTokens>?> OfSession(AgentId target, SessionId session, CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<ModelTokens>?>(null);
    }
}

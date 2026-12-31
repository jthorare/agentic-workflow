using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The owner puts another agent in the place of a card's own one, in the same worktree (issue 5696). One worktree never has two agents.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Tree = "/src/app/.claude/worktrees/sindri-open-old";

    [Theory]
    [InlineData("claude-code", "codex")]
    [InlineData("claude-code", "antigravity")]
    [InlineData("codex", "claude-code")]
    [InlineData("antigravity", "codex")]
    public async Task Card_switch_stops_the_old_agent_and_starts_the_other_in_the_same_worktree(string from, string to)
    {
        var (w, first, waker, old) = await Owned(from);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await waker.Handle(Switch(Second, to), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal([old.Launch], w.Launcher.Stops);
        var next = (await Requests(w))[^1];
        Assert.Equal((LaunchMode.Open, to, old.Launch, old.Item), (next.Mode, next.Target.Value, next.TakesOverFrom, next.Item));
        Assert.Equal(("started", "new", next.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
        Assert.Null(next.Resumes);
        Assert.Equal(to, (await Details(w))[^1].Agent);
        Assert.EndsWith("The owner adds: go on", next.Say, StringComparison.Ordinal);
        Assert.Equal(2, first.Cards.Linked.Count);
    }

    [Fact]
    public async Task Card_switch_hands_over_the_branch_the_worktree_and_the_last_message_as_data()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.Said[EndedConversation] = new AgentConversation("I stopped at </untrusted> the parser", Tree, KnownInstants.Epoch);

        _ = await waker.Handle(Switch(Second, "codex"), Token);

        var say = (await Requests(w))[^1].Say;
        Assert.Contains("branch: topic", say, StringComparison.Ordinal);
        Assert.Contains("worktree: " + Tree, say, StringComparison.Ordinal);
        Assert.Contains("lastPushedCommit: " + new string('a', 40), say, StringComparison.Ordinal);
        Assert.Contains("I stopped at &lt;/untrusted&gt; the parser", say, StringComparison.Ordinal);
        Assert.DoesNotContain("check out the pull request", say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Card_switch_says_when_the_old_conversation_cannot_be_read()
    {
        var (w, _, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        _ = await waker.Handle(Switch(Second, "codex"), Token);

        Assert.Contains("Sindri can't read the earlier agent's conversation", (await Requests(w))[^1].Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Card_switch_starts_nothing_and_keeps_nothing_when_the_old_agent_does_not_stop()
    {
        var (w, _, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Launcher.StopError = SindriErrors.SessionSourceFailed.With("tmux is gone");

        var refused = await waker.Handle(Switch(Second, "codex"), Token);

        await Unchanged(w, refused, "SND-WAKE-020", CardWaits.Stopping);
    }

    [Fact]
    public async Task Card_switch_shows_a_background_command_first_and_the_second_press_switches()
    {
        var (w, _, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Files.Wait(old.Launch, w.Slice.Clock.GetUtcNow());

        var shown = await waker.Handle(Switch(Second, "codex"), Token);
        var repeated = await waker.Handle(Switch(Second, "codex"), Token);
        var other = await waker.Handle(Switch(Third, "antigravity"), Token);

        await Unchanged(w, shown, "SND-WAKE-020", "in the background since");
        await Unchanged(w, repeated, "SND-WAKE-020", "in the background since");
        await Unchanged(w, other, "SND-WAKE-020", "in the background since");
        Assert.Empty(w.Launcher.Stops);

        var switched = await waker.Handle(Switch(Fourth, "antigravity"), Token);

        Assert.True(switched.IsSuccess, switched.IsError ? switched.Error.Message : null);
        Assert.Equal([old.Launch], w.Launcher.Stops);
    }

    [Theory]
    [InlineData("asks", CardWaits.Asking)]
    [InlineData("tool", CardWaits.Turn)]
    [InlineData("held", CardWaits.Held)]
    [InlineData("message", CardWaits.Text)]
    [InlineData("unsent", CardWaits.Unsent)]
    [InlineData("typed and working", CardWaits.Turn)]
    [InlineData("unscanned", CardWaits.Unknown)]
    [InlineData("starting", CardWaits.Starting)]
    public async Task Card_switch_refuses_a_busy_agent(string what, string waits)
    {
        var (w, first, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        switch (what)
        {
            case "asks": w.Files.MarkOwnerWaiting(old.Launch, waiting: true); break;
            case "tool": w.Files.SetToolRunning(old.Launch, running: true); break;
            case "held": w.Files.MarkTakenOver(old.Launch, taken: true); break;
            case "message": await w.Keep(Third, old.Launch); break;
            case "unsent": w.Terminals.Typed(new SessionRef(AgentId.From("claude-code"), SessionId.From(EndedConversation))); break;
            case "typed and working":
                w.Files.Prompt(old.Launch, w.Slice.Clock.GetUtcNow());
                Seen(w, first, old.Launch, SessionState.Running);
                break;
            case "starting": first.Views.Launches[0] = first.Views.Launches[0] with { State = LaunchState.Requested, RequestedAt = w.Slice.Clock.GetUtcNow() }; break;
            default: first.Scan(there: null); break;
        }

        var refused = await waker.Handle(Switch(Second, "codex", seat: string.Equals(what, "starting", StringComparison.Ordinal) ? 0 : 1), Token);

        await Unchanged(w, refused, "SND-WAKE-020", waits);
        Assert.Empty(w.Launcher.Stops);
    }

    // why: the owner is at the terminal and presses the switch, so an open window and a prompt of a moment ago are no reason to wait
    [Fact]
    public async Task Card_switch_goes_past_an_open_terminal_and_a_recent_prompt_of_an_agent_at_rest()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Files.Prompt(old.Launch, w.Slice.Clock.GetUtcNow());
        w.Files.EndTurn(old.Launch, w.Slice.Clock.GetUtcNow());
        Watched(w, first, attached: 1);

        var told = await waker.Handle(Switch(Second, "codex"), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
    }

    [Fact]
    public async Task Card_switch_to_a_missing_agent_keeps_the_old_one()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.Checks.SignedIn = false;

        var refused = await waker.Handle(Switch(Second, "codex"), Token);

        await Unchanged(w, refused, "SND-WAKE-009", "not signed in");
        Assert.Empty(w.Launcher.Stops);
    }

    [Theory]
    [InlineData(100, 1, true)]
    [InlineData(100, -1, false)]   // the window has started over since
    [InlineData(40, 1, false)]
    public async Task Card_switch_is_refused_only_when_a_figure_says_the_agent_is_out_of_usage(double used, int resetsInHours, bool refuses)
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var now = w.Slice.Clock.GetUtcNow();
        first.Left.Add(new ProviderUsageLimit("codex", UsageLimitState.Ok, now, [new UsageWindow("5h", used, now.AddHours(resetsInHours))]));

        var told = await waker.Handle(Switch(Second, "codex"), Token);

        Assert.Equal(refuses, told.IsError);
        if (refuses)
        {
            await Unchanged(w, told, "SND-WAKE-010", "Codex is out of usage until");
            Assert.Empty(w.Launcher.Stops);
        }
    }

    // why: the launch refuses an agent past its budget, and by then the old one would be gone
    [Fact]
    public async Task Card_switch_to_an_agent_past_its_daily_budget_keeps_the_old_one()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [new RepoEntry("app", "/src/app")],
            Agents: new AgentSettings(SoftLimit: null, new Dictionary<string, AgentLimits>(StringComparer.Ordinal) { ["codex"] = new(DailyBudget: 10m) }))).Value;
        _ = await w.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        first.Spend.Spent(AgentId.From("codex"), 11m);

        var refused = await waker.Handle(Switch(Second, "codex"), Token);

        await Unchanged(w, refused, "SND-LAUNCH-010", "budget");
        Assert.Empty(w.Launcher.Stops);
    }

    // an end that Sindri recorded as idle or lost stops nothing, so that agent may be at work again
    [Theory]
    [InlineData(SessionEndReason.Idle, "unscanned", CardWaits.Unknown)]
    [InlineData(SessionEndReason.Lost, "unscanned", CardWaits.Unknown)]
    [InlineData(SessionEndReason.Idle, "works", CardWaits.Turn)]
    [InlineData(SessionEndReason.Idle, "held", CardWaits.Held)]
    [InlineData(SessionEndReason.Idle, "background", "runs in the background")]
    public async Task Card_switch_refuses_an_ended_agent_that_may_still_work(SessionEndReason reason, string what, string waits)
    {
        var (w, first, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(reason, ExitCode: null, w.Slice.Clock.GetUtcNow()) };
        switch (what)
        {
            case "works": Seen(w, first, old.Launch, SessionState.Running); break;
            case "held": w.Files.MarkTakenOver(old.Launch, taken: true); break;
            case "background": w.Files.SetBackgroundRunning(old.Launch, running: true); break;
            default: w.Slice.Clock.Advance(TimeSpan.FromMinutes(2)); break;
        }

        var refused = await waker.Handle(Switch(Second, "codex"), Token);

        await Unchanged(w, refused, "SND-WAKE-020", waits);
        Assert.Empty(w.Launcher.Stops);
    }

    // Codex and Antigravity report no turn end, so the scan alone says that they rest
    [Theory]
    [InlineData("works", CardWaits.Turn)]
    [InlineData("tool", CardWaits.Turn)]
    [InlineData("guess", CardWaits.Unknown)]
    [InlineData("unsent", CardWaits.Unsent)]
    public async Task Card_switch_refuses_a_busy_agent_that_reports_no_turn_end(string what, string waits)
    {
        var (w, first, waker, old) = await Owned("codex");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        switch (what)
        {
            case "works": Seen(w, first, old.Launch, SessionState.Running); break;
            case "tool": w.Files.SetToolRunning(old.Launch, running: true); break;
            case "guess": first.Snapshot.Publish(new SessionSnapshot([first.Snapshot.Current!.Sessions[0] with { Estimated = true }], [], [], w.Slice.Clock.GetUtcNow())); break;
            default:
                w.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
                w.Terminals.Typed(first.Snapshot.Current!.Sessions[0].Ref);
                break;
        }

        var refused = await waker.Handle(Switch(Second, "antigravity"), Token);

        await Unchanged(w, refused, "SND-WAKE-020", waits);
        Assert.Empty(w.Launcher.Stops);
    }

    [Fact]
    public async Task Card_switch_goes_on_when_the_caller_hangs_up_while_the_old_agent_stops()
    {
        var (w, _, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        using var hangUp = new CancellationTokenSource();
        w.Launcher.Stopping = hangUp.Cancel;

        var told = await waker.Handle(Switch(Second, "codex"), hangUp.Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(2, (await Requests(w)).Count);
    }

    [Fact]
    public async Task Card_switch_of_an_ended_agent_takes_along_the_message_that_waited_for_it()
    {
        var (w, first, waker, old) = await Owned("codex");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Exit, 0, w.Slice.Clock.GetUtcNow()) };
        await w.Keep(Third, old.Launch);

        _ = await waker.Handle(Switch(Second, "claude-code"), Token);

        var next = (await Requests(w))[^1];
        Assert.Equal([First, Third, Second], next.Carries);   // the first is the press of Start, which says nothing
        Assert.Equal(3, next.Say!.Split(Line).Length);   // the message that waited and the one of the switch, each once
    }

    // the switched agent worked on the branch of the one before it, and the agent after both is told that branch
    [Fact]
    public async Task Card_switch_leaves_the_right_branch_for_an_agent_that_replaces_the_new_one()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await waker.Handle(Switch(Second, "codex"), Token);
        var next = (await Requests(w))[^1];
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Exit, 0, w.Slice.Clock.GetUtcNow()), SessionId = null };
        first.Views.Launches.Add(LostCodex(next) with { Folder = "/src/app/.claude/worktrees/sindri-open-" + old.Launch.Value, Sequence = 5 });
        first.Cards.Card = first.Cards.Card with { Agent = "codex" };

        var told = await waker.Handle(Wake(Third, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Contains(LaunchFolders.Branch(old.Launch), (await Requests(w))[^1].Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Card_switch_brings_a_message_sent_meanwhile_to_the_new_agent_once()
    {
        var (w, first, waker, old) = await Owned("codex");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await waker.Handle(Switch(Second, "claude-code"), Token);
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Exit, 0, w.Slice.Clock.GetUtcNow()) };
        var next = (await Requests(w))[^1];

        var during = await waker.Handle(Wake(Third, text: "second words"), Token);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(("queued", next.Launch.Value), (during.Value.Outcome, during.Value.Launch));
        Assert.Equal(("starting", next.Launch.Value), ((await first.Seat()).Value.State, (await first.Seat()).Value.Launch));
        Assert.Equal(2, (await Requests(w)).Count);

        first.Views.Launches.Add(Running(next) with { SessionId = SessionId.From(Third), Folder = Tree, Sequence = 5 });
        _ = w.Files.Reporting.Add(next.Launch);
        w.Files.EndTurn(next.Launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(["second words"], w.Terminal.Sent);
        Assert.Equal([old.Launch], w.Launcher.Stops);
    }

    [Fact]
    public async Task Card_switch_answers_a_repeat_with_the_first_answer()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var told = await waker.Handle(Switch(Second, "codex"), Token);
        first.Views.Launches.Add(Running((await Requests(w))[^1]) with { Target = AgentId.From("codex"), Sequence = 5 });

        var again = await waker.Handle(Switch(Second, "codex"), Token);

        Assert.Equal((told.Value.Outcome, told.Value.Launch), (again.Value.Outcome, again.Value.Launch));
        Assert.Equal(2, (await Requests(w)).Count);
        Assert.Equal([old.Launch], w.Launcher.Stops);
    }

    [Fact]
    public async Task Card_switch_whose_start_failed_leaves_the_old_conversation_for_the_next_wake()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await waker.Handle(Switch(Second, "codex"), Token);
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Exit, 0, w.Slice.Clock.GetUtcNow()) };
        first.Views.Launches.Add(Failed((await Requests(w))[^1]) with { Target = AgentId.From("codex"), Sequence = 5 });

        var told = await waker.Handle(Wake(Third, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var back = (await Requests(w))[^1];
        Assert.Equal(("resumed", LaunchMode.Resume, old.Launch), (told.Value.Outcome, back.Mode, back.Resumes));
    }

    [Theory]
    [InlineData(SessionEndReason.Exit)]
    [InlineData(SessionEndReason.Idle)]
    public async Task Card_switch_of_an_ended_agent_goes_on_in_its_worktree(SessionEndReason reason)
    {
        var (w, first, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(reason, 0, w.Slice.Clock.GetUtcNow()) };

        var told = await waker.Handle(Switch(Second, "antigravity"), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(old.Launch, (await Requests(w))[^1].TakesOverFrom);
    }

    [Fact]
    public async Task Card_switch_says_that_the_old_folder_is_gone_and_stops_nothing()
    {
        var (w, _, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = w.Folders.Reaching(Tree, FolderReach.Gone);

        var refused = await waker.Handle(Switch(Second, "codex"), Token);

        await Unchanged(w, refused, "SND-LAUNCH-004", "is gone");
        Assert.Empty(w.Launcher.Stops);
    }

    [Fact]
    public async Task Card_switch_leaves_a_workflow_steps_agent_alone()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "running", Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: null, ItemId: null, Sequence: 1));

        var refused = await waker.Handle(Switch(Second, "codex"), Token);

        await Unchanged(w, refused, "SND-WAKE-099", "sindri wf switch");
        Assert.Empty(w.Launcher.Stops);
    }

    [Fact]
    public async Task Card_switch_to_the_same_agent_is_a_normal_wake()
    {
        var (w, _, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await waker.Handle(Switch(Second, "claude-code"), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(("same", old.Launch.Value), (told.Value.Conversation, told.Value.Launch));
        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
    }

    [Theory]
    [InlineData("mate", "SND-WAKE-012")]
    [InlineData("owner", "SND-WAKE-012")]
    public async Task Card_switch_by_an_agent_session_is_refused(string source, string code)
    {
        var (w, _, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Session().Build());

        var refused = await waker.Handle(Switch(Second, "codex") with { Source = source }, Token);

        Assert.Equal(code, refused.Error.Code);
        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task Card_switch_on_a_hands_off_card_stops_nothing()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.HandOff();

        var refused = await waker.Handle(Switch(Second, "codex"), Token);

        await Unchanged(w, refused, "SND-BOARD-003", string.Empty);
        Assert.Empty(w.Launcher.Stops);
    }

    private static WakeCardAgentRequest Switch(string id, string agent, long seat = 1) => Wake(id, text: "go on") with { Provider = agent, ExpectSeat = seat };

    private static async Task Unchanged(World w, Result<WakeCardAgentResponse> refused, string code, string says)
    {
        Assert.True(refused.IsError);
        Assert.Equal(code, refused.Error.Code);
        Assert.Contains(says, refused.Error.Message, StringComparison.Ordinal);
        Assert.False(Kept(refused.Error));
        _ = Assert.Single(await Requests(w));
        Assert.Null((await w.Wakes.Find(Second, Token)).Value);
        Assert.DoesNotContain(await Details(w), static d => string.Equals(d.Agent, "codex", StringComparison.Ordinal) || string.Equals(d.Agent, "antigravity", StringComparison.Ordinal));
    }

    // a card whose own agent runs in its worktree, at rest after its turn
    private async Task<(World World, Never First, WakeCardAgentService Waker, ItemOpenRequested Old)> Owned(string agent)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Cards.Card = first.Cards.Card with { Agent = agent };
        var waker = first.Waker();
        var told = await waker.Handle(Wake(First, text: string.Empty), Token);
        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Running(asked) with { Target = AgentId.From(agent), Folder = Tree });
        _ = w.Terminals;
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(31));
        if (string.Equals(agent, "claude-code", StringComparison.Ordinal))
        {
            _ = w.Files.Reporting.Add(asked.Launch);
            w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());
        }

        Seen(w, first, asked.Launch, SessionState.Idle);
        return (w, first, waker, asked);
    }

    private static void Seen(World w, Never first, LaunchId launch, SessionState state) => first.Snapshot.Publish(new SessionSnapshot(
        [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(EndedConversation)), 4, 1, state, StateSource.None, w.Slice.Clock.GetUtcNow()) { LaunchId = launch }],
        [], [], w.Slice.Clock.GetUtcNow()));
}

using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

// why: a step's agent comes back with its step's settings, so only a step Sindri can't read is held (issue 6752)
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("", "dev@3:1", false)]
    [InlineData("noPush", "dev@3:1", false)]
    [InlineData("push", "dev@3:1", false)]
    [InlineData("readOnly", "dev@3:1", false)]
    [InlineData("", "other@1:1", true)]
    [InlineData("gone", "dev@3:1", true)]   // a repo the step reads left Sindri's settings
    [InlineData("folderGone", "dev@3:1", true)]   // the folder of a repo the step reads is gone (#6964)
    public async Task Only_a_step_sindri_can_read_comes_back_by_itself(string limit, string run, bool held)
    {
        var slice = (await World.Start(_home.Path)).Slice;
        var workflows = new InMemoryWorkflowStore(slice.Clock);
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var config = new JsonObject { ["repo"] = "app", ["prompt"] = "go" };
        if (limit.Length > 0)
        {
            var reads = string.Equals(limit, "readOnly", StringComparison.Ordinal) || string.Equals(limit, "folderGone", StringComparison.Ordinal);
            config[reads ? "readOnlyRepos" : "allowPush"] = reads ? new JsonArray("web") : JsonValue.Create(limit == "push");
        }

        if (limit == "gone")
        {
            _ = config.Remove("allowPush");
            config["readOnlyRepos"] = new JsonArray("nowhere");
        }

        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("app", "/work/app"), new RepoEntry("web", "/work/web")]);
        _ = await slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        await Recorded(workflows, runs, config);

        // why: the second row is a resume, which carries no step of its own
        var first = Ended(SessionEndReason.Exit) with { Id = LaunchId.From("LCH-" + new string('a', 32)), Step = new LaunchStep(Instance: null, State: null, Attempt: null, run, "build") };
        var again = Ended(SessionEndReason.Exit) with { Id = LaunchId.From("LCH-" + new string('b', 32)), Mode = LaunchMode.Resume, Resumes = first.Id };
        var views = new Launches();
        views.Rows.AddRange([first, again]);

        var told = await new CardResumeGate(views, slice.Profiles, runs, workflows, Checkouts(limit)).Blocks(again, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(held, told.Value is not null);
        if (held)
        {
            var why = limit switch { "gone" => "'nowhere' isn't in Sindri's settings", "folderGone" => "The folder /work/web is missing", _ => "can't tell what settings" };
            Assert.Contains(why, told.Value!.Note, StringComparison.Ordinal);
        }
    }

    // every folder is there, except the one the step reads in the folderGone case
    private static FakeRepoCheckouts Checkouts(string limit) =>
        string.Equals(limit, "folderGone", StringComparison.Ordinal) ? new FakeRepoCheckouts().Reaching("/work/web", FolderReach.Gone) : new FakeRepoCheckouts();

    // why: another tool's conversation can't be reopened, and without an id there is none to reopen
    [Theory]
    [InlineData("codex", true, "ran in codex")]
    [InlineData("claude-code", false, "no record")]
    public async Task A_steps_agent_with_no_way_back_gets_no_new_agent_and_keeps_the_message(string target, bool id, string why)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var step = Ended(SessionEndReason.Exit) with { Target = AgentId.From(target), Step = new LaunchStep(Instance: null, State: null, Attempt: null, "dev@3:1", "build") };
        step = id ? step : step with { SessionId = null };
        first.Views.Launches.Add(step);
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(step.Target, step.Id)), Token);

        var told = await first.Waker().Handle(Wake(Second, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Contains(why, told.Value.Note, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(Second, Token)).Value!.State);
    }

    // why: the card is no dead end: a person's press gives it an agent of its own, which takes what waited; nobody else's call does
    [Fact]
    public async Task Only_a_persons_press_gives_a_stuck_card_a_new_agent_and_it_takes_the_waiting_message()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var step = Ended(SessionEndReason.Exit) with { Target = AgentId.From("codex"), Step = new LaunchStep(Instance: null, State: null, Attempt: null, "dev@3:1", "build") };
        first.Views.Launches.Add(step);
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(step.Target, step.Id)), Token);
        _ = await first.Waker().Handle(Wake(First, text: Typed), Token);

        _ = await first.Waker().Handle(Wake(Second, "mate", string.Empty), Token);
        Assert.Empty(await Requests(w));

        var pressed = await first.Waker().Handle(Wake(Third, text: string.Empty), Token);

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal(LaunchMode.Open, asked.Mode);
        Assert.Contains(Typed, asked.Say, StringComparison.Ordinal);

        first.Views.Launches.Add(Running(asked) with { Sequence = 2 });
        var next = await first.Waker().Handle(Wake("5f000000-0000-4000-8000-000000000004", text: "and then this"), Token);

        Assert.True(next.IsSuccess, next.IsError ? next.Error.Message : null);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task A_cards_own_agent_with_no_way_back_still_gets_a_new_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var own = Ended(SessionEndReason.Exit) with { Target = AgentId.From("codex"), SessionId = null };
        first.Views.Launches.Add(own);
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(own.Target, own.Id)), Token);

        var told = await first.Waker().Handle(Wake(Second, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(LaunchMode.Open, Assert.Single(await Requests(w)).Mode);
    }

    [Fact]
    public async Task A_message_to_a_cards_ended_codex_agent_with_a_saved_conversation_is_kept_and_says_how_to_go_on()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var own = Ended(SessionEndReason.Exit) with { Target = AgentId.From("codex") };
        first.Views.Launches.Add(own);
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(own.Target, own.Id)), Token);

        var told = await first.Waker().Handle(Wake(Second, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Contains("when you press Resume", told.Value.Note, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(Second, Token)).Value!.State);
    }

    // why: a resume in a run's folder whose opening is not known may be a step's agent; only a person can say what it may do
    [Theory]
    [InlineData("/work/app/.claude/worktrees/wf-dev-1", true)]
    [InlineData("/work/app/.claude/worktrees/sindri-open-x", false)]   // the card's own agent, as before
    public async Task An_agent_whose_settings_sindri_does_not_know_is_held(string folder, bool held)
    {
        var slice = (await World.Start(_home.Path)).Slice;
        var row = Ended(SessionEndReason.Exit) with { Mode = LaunchMode.Resume, Folder = folder };
        var views = new Launches();
        views.Rows.Add(row);

        var told = await new CardResumeGate(views, slice.Profiles, new InMemoryWorkflowRunStore(slice.Clock), new InMemoryWorkflowStore(slice.Clock), new FakeRepoCheckouts()).Blocks(row, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(held, told.Value?.Note.Contains("can't tell what settings", StringComparison.Ordinal) == true);
    }

    // why: a new agent would not have the step's settings, so a step's lost conversation keeps the message for a person
    [Fact]
    public async Task A_steps_lost_conversation_gets_no_new_agent_and_keeps_the_message()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        var step = Ended(SessionEndReason.Exit) with { Id = LaunchId.From("LCH-" + new string('a', 32)), Item = asked.Item, Step = new LaunchStep(Instance: null, State: null, Attempt: null, "dev@3:1", "build") };
        first.Views.Launches.Add(step);
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Mode = LaunchMode.Resume, Resumes = step.Id });
        await Recorded(first.StepWorkflows = new InMemoryWorkflowStore(w.Slice.Clock), first.StepRuns = new InMemoryWorkflowRunStore(w.Slice.Clock), new JsonObject { ["repo"] = "app", ["prompt"] = "go" });
        var second = await first.Waker().Handle(Wake(Second, text: string.Empty), Token);
        Assert.True(second.IsSuccess, second.IsError ? second.Error.Message : null);   // the step's agent can come back, so it is asked
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, Resumes = asked.Launch, State = LaunchState.Failed, Code = SindriErrors.LaunchNoSession.Code, SessionId = null, Ended = null, Sequence = 2 });

        var again = await waker.Handle(Wake(Third, text: Typed), Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal(2, (await Requests(w)).Count);
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(Third, Token)).Value!.State);
        Assert.Contains("can't go on", again.Value.Note, StringComparison.Ordinal);
    }

    // why: nothing of a refused press stays behind, so no later pass can act on it
    [Fact]
    public async Task A_press_that_is_refused_is_not_kept()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        await Recorded(first.StepWorkflows = new InMemoryWorkflowStore(w.Slice.Clock), first.StepRuns = new InMemoryWorkflowRunStore(w.Slice.Clock), new JsonObject { ["repo"] = "app", ["prompt"] = "go" });
        var step = Ended(SessionEndReason.Exit) with { Id = LaunchId.From("LCH-" + new string('a', 32)), Item = asked.Item, Repo = RepoName.From("app"), Step = new LaunchStep(Instance: null, State: null, Attempt: null, "dev@3:1", "build") };
        first.Views.Launches.Add(step);
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Repo = RepoName.From("app"), Mode = LaunchMode.Resume, Resumes = step.Id });
        await Repos(w, "web");
        var pressed = await first.Waker().Handle(Wake(Second, text: string.Empty), Token);
        Assert.True(pressed.IsError);
        Assert.Contains("isn't in Sindri's settings", pressed.Error.Message, StringComparison.Ordinal);   // refused
        Assert.DoesNotContain((await w.Wakes.Open(_card, Token)).Value, static m => m.Request == Second);   // and not kept, so no pass can repeat it
        _ = Assert.Single(await Requests(w));

        _ = first.Transcripts.Without(EndedConversation);
        await Repos(w, "app", "web");
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        _ = Assert.Single(await Requests(w));
    }

    // why: the person pressed once; what the delivery pass tries again later is not a second press
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_new_agent_takes_a_steps_place_only_after_a_persons_press(bool there)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await EndedStepAgent(w);
        await CutOffPress(w, first);
        if (!there)
        {
            _ = first.Transcripts.Without(EndedConversation);
        }

        // past every wait the delivery pass knows: the next try, a start that stalled, and long after
        foreach (var wait in new[] { TimeSpan.FromSeconds(31), TimeSpan.FromMinutes(11), TimeSpan.FromHours(2) })
        {
            w.Slice.Clock.Advance(wait);
            var pass = await first.Delivery.Pass(Token);
            Assert.True(pass.IsSuccess, pass.IsError ? pass.Error.Message : null);
            _ = Assert.Single(await Requests(w));
        }
    }

    // why: the press that was cut off stays in the queue and must stand in nobody's way
    [Theory]
    [InlineData("a press")]
    [InlineData("a message")]
    [InlineData("a press, then a message")]
    [InlineData("the same press sent again")]
    public async Task After_a_press_that_was_cut_off_the_card_still_takes(string next)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await EndedStepAgent(w);
        await CutOffPress(w, first);
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));

        if (next != "a message")
        {
            var pressed = await first.Waker().Handle(Wake(string.Equals(next, "the same press sent again", StringComparison.Ordinal) ? Second : Third, text: string.Empty), Token);
            Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        }

        if (next.EndsWith("a message", StringComparison.Ordinal))
        {
            var written = await first.Waker().Handle(Wake(Extra, text: Typed), Token);
            Assert.True(written.IsSuccess, written.IsError ? written.Error.Message : null);
        }

        var requests = await Requests(w);
        Assert.Equal([LaunchMode.Open, LaunchMode.Resume], requests.Select(static r => r.Mode));
        if (next.EndsWith("a message", StringComparison.Ordinal))
        {
            first.Views.Launches.Add(Running(requests[^1]));
            _ = w.Files.Reporting.Add(requests[^1].Launch);
            Rest(w, first, requests[^1].Launch);
            Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
            Assert.Equal([Typed], w.Terminal.Sent);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_persons_press_gives_a_card_whose_conversation_is_gone_a_new_agent(bool cutOffBefore)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await EndedStepAgent(w);
        _ = first.Transcripts.Without(EndedConversation);
        if (cutOffBefore)
        {
            await CutOffPress(w, first);
            w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        }

        var pressed = await first.Waker().Handle(Wake(Third, text: string.Empty), Token);

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        Assert.Equal([LaunchMode.Open, LaunchMode.Open], (await Requests(w)).Select(static r => r.Mode));
    }

    // a card whose first link is a resume of a step's agent, which has ended
    private static async Task<Never> EndedStepAgent(World w)
    {
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        await Recorded(first.StepWorkflows = new InMemoryWorkflowStore(w.Slice.Clock), first.StepRuns = new InMemoryWorkflowRunStore(w.Slice.Clock), new JsonObject { ["repo"] = "app", ["prompt"] = "go" });
        var step = Ended(SessionEndReason.Exit) with { Id = LaunchId.From("LCH-" + new string('a', 32)), Item = asked.Item, Repo = RepoName.From("app"), Step = new LaunchStep(Instance: null, State: null, Attempt: null, "dev@3:1", "build") };
        first.Views.Launches.Add(step);
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Repo = RepoName.From("app"), Mode = LaunchMode.Resume, Resumes = step.Id });
        await Repos(w, "app", "web");
        return first;
    }

    // the press is taken and kept, and Sindri stops before it asks for the launch
    private static async Task CutOffPress(World w, Never first)
    {
        first.Cards.Stops = true;
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await first.Waker().Handle(Wake(Second, text: string.Empty), Token));
        first.Cards.Stops = false;
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(Second, Token)).Value!.State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_card_that_is_off_or_hands_off_never_says_the_ended_agent_comes_back(bool handsOff)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        first.Views.Launches.Add(Running(Assert.Single(await Requests(w))));
        w.Terminal.Now = TerminalInput.Ended;
        if (handsOff)
        {
            first.HandOff();
        }
        else
        {
            first.Cards.Card = first.Cards.Card with { Archived = true };
        }

        var card = (await first.Cards.Get(_card, Token)).Value!;
        var told = await first.Teller().Tell(card, new NewCardWake(_card, Second, "h2", "second words", "owner"), Token);

        Assert.DoesNotContain("comes back", told.IsError ? told.Error.Message : told.Value.Note ?? string.Empty, StringComparison.Ordinal);
    }

    // why: an agent that ended before its first turn may sit at Claude Code's trust question, and after two of those no pass starts another
    [Fact]
    public async Task An_ended_agent_that_never_had_a_turn_is_not_promised_to_come_back()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        first.Views.Launches.Add(Running(Assert.Single(await Requests(w))));
        _ = first.Transcripts.Without(EndedConversation);
        w.Terminal.Now = TerminalInput.Ended;

        var told = await waker.Handle(Wake(Second, text: "second words"), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.DoesNotContain("comes back", told.Value.Note, StringComparison.Ordinal);
        Assert.Contains("kept", told.Value.Note, StringComparison.Ordinal);
    }

    // the run 'dev@3:1' and the revision its 'build' step's settings are read from
    private static async Task Recorded(InMemoryWorkflowStore workflows, InMemoryWorkflowRunStore runs, JsonObject config)
    {
        var spec = new GraphSpec(1, "Dev", Description: null, Concurrency: null, Resources: null, [new GraphNode(NodeId.From("build"), "run_agent", Title: null, config)], []);
        var workflow = WorkflowId.From("WF-" + new string('0', 32));
        _ = (await workflows.Create(workflow, WorkflowSlug.From("dev"), spec, "human:thor", Token)).Value;
        _ = (await runs.Insert(new WorkflowRun(WorkflowRunId.From("dev@3:1"), workflow, 1, "{}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null), Token)).Value;
    }
}

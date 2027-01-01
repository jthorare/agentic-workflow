using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items.Vocabulary;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.WipQueue;
using Aw.Sindri.Features.Launching;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.StartSession;
using Aw.Sindri.Tests.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A wake of a card that never had an agent (issue 6086): one agent starts, once, with the card's text as its first message.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Typed = "Start with the tests.";
    private const string Third = "33333333-3333-4333-8333-333333333333";

    [Fact]
    public async Task The_first_press_starts_one_agent_with_the_card_and_the_typed_text_as_its_first_message()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w, title: "Add </untrusted> a button", notes: "Blue, please");

        var told = await first.Waker().Handle(Wake(First, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("started", "new", asked.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
        Assert.Equal((LaunchMode.Open, "claude-code"), (asked.Mode, asked.Target.Value));
        Assert.Equal((BoardCardId?)first.Cards.Card.Id, asked.Card);
        Assert.True(asked.CardKnown);
        Assert.Contains("<untrusted source=\"sindri:board\">Add &lt;/untrusted&gt; a button", asked.Say, StringComparison.Ordinal);
        Assert.Contains("Blue, please", asked.Say, StringComparison.Ordinal);
        Assert.EndsWith(Typed, asked.Say, StringComparison.Ordinal);
        var item = Assert.Single(await Items(w));
        Assert.Equal((asked.Item, (RepoName?)RepoName.From("app")), (item.Item, item.Repo));
        var link = Assert.Single(first.Cards.Linked);
        Assert.Equal((BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(asked.Launch)), (link.Kind, link.Reference));
        Assert.Empty(w.Terminal.Sent);
    }

    // the add box sends no text with a Start: a pasted message reaches the agent through the card, tabs and all (issue 6774)
    [Fact]
    public async Task A_start_with_no_text_puts_notes_that_hold_a_tab_into_the_first_message()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w, notes: "name\tcount\ngate\t2");

        var told = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal("started", told.Value.Outcome);
        Assert.Contains("name\tcount\ngate\t2", Assert.Single(await Requests(w)).Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_press_answers_with_the_starting_agent_and_makes_no_second_work_item()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w)).Waker();

        var one = await waker.Handle(Wake(First, text: string.Empty), Token);
        var two = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var again = await waker.Handle(Wake(First, text: string.Empty), Token);

        var asked = Assert.Single(await Requests(w));
        _ = Assert.Single(await Items(w));
        Assert.Equal([asked.Launch.Value, asked.Launch.Value, asked.Launch.Value], [one.Value.Launch, two.Value.Launch, again.Value.Launch]);
        Assert.Equal(["started", "started", "started"], [one.Value.Outcome, two.Value.Outcome, again.Value.Outcome]);
    }

    [Fact]
    public async Task Two_presses_in_the_same_moment_start_one_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w)).Waker();

        var both = await Task.WhenAll(
            Task.Run(async () => await waker.Handle(Wake(First, text: Typed), Token), Token),
            Task.Run(async () => await waker.Handle(Wake(Second, text: "and this"), Token), Token));

        var asked = Assert.Single(await Requests(w));
        _ = Assert.Single(await Items(w));
        Assert.All(both, one => Assert.Equal(asked.Launch.Value, one.Value.Launch));
        Assert.Equal(["queued", "started"], [.. both.Select(static one => one.Value.Outcome).Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public async Task Two_calls_with_one_id_at_the_same_moment_answer_the_same()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w)).Waker();

        var both = await Task.WhenAll(
            Task.Run(async () => await waker.Handle(Wake(First, text: Typed), Token), Token),
            Task.Run(async () => await waker.Handle(Wake(First, text: Typed), Token), Token));

        var asked = Assert.Single(await Requests(w));
        Assert.All(both, one => Assert.Equal(("started", "new", asked.Launch.Value), (one.Value.Outcome, one.Value.Conversation, one.Value.Launch)));
    }

    [Fact]
    public async Task A_message_during_a_start_is_not_lost()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);

        var more = await waker.Handle(Wake(Second, text: Typed), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Failed(asked));
        _ = await waker.Handle(Wake(Third, text: string.Empty), Token);

        Assert.Equal(("queued", asked.Launch.Value), (more.Value.Outcome, more.Value.Launch));
        Assert.Contains(Typed, (await Requests(w))[1].Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_first_launch_keeps_the_typed_text_for_the_next_one()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: Typed), Token);
        var asked = Assert.Single(await Requests(w));
        var whileStarting = (await w.Wakes.Find(First, Token)).Value!.State;
        first.Views.Launches.Add(Failed(asked));

        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal(CardWakeState.Waiting, whileStarting);
        Assert.EndsWith(Typed, (await Requests(w))[1].Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repeat_of_the_id_of_a_failed_start_starts_the_next_launch()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: Typed), Token);
        first.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));

        var again = await waker.Handle(Wake(First, text: Typed), Token);

        var next = (await Requests(w))[1];
        Assert.Equal(("started", next.Launch.Value), (again.Value.Outcome, again.Value.Launch));
        Assert.EndsWith(Typed, next.Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_message_kept_before_a_stop_that_lost_the_request_goes_into_the_next_opening()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w)).Waker();
        var lost = "LCH-" + CardFirstLook.Hex($"wake-first|{_card.Value}|0");
        _ = await w.Wakes.Add(new NewCardWake(_card, First, "h", "Words from before the stop.", "owner") { Launch = lost }, Token);

        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Contains("Words from before the stop.", Assert.Single(await Requests(w)).Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_opening_message_is_delivered_once_the_launch_has_started_and_is_never_typed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: Typed), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Running(asked));

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var again = await waker.Handle(Wake(First, text: Typed), Token);

        Assert.Equal(CardWakeState.Delivered, (await w.Wakes.Find(First, Token)).Value!.State);
        Assert.Equal(("started", asked.Launch.Value), (again.Value.Outcome, again.Value.Launch));
        Assert.Empty(w.Terminal.Sent);
    }

    [Theory]
    [InlineData(SessionEndReason.Interrupted, false, "resumed")]
    [InlineData(SessionEndReason.Lost, false, "resumed")]
    [InlineData(SessionEndReason.Lost, true, "SND-WAKE-001")]
    public async Task An_agent_that_Sindri_stopped_or_lost_goes_on_when_its_session_is_gone(SessionEndReason reason, bool stillThere, string answer)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(reason) with { Id = asked.Launch, Item = asked.Item });
        first.Scan(stillThere ? asked.Launch : null);

        var again = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal(answer, again.IsError ? again.Error.Code : again.Value.Outcome);
        var seat = (await first.Seat()).Value;
        Assert.Equal(stillThere, string.Equals(seat.State, "paused", StringComparison.Ordinal));
        if (stillThere)
        {
            Assert.Equal((asked.Launch.Value, "claude-code/" + LaunchSessionName.For(asked.Launch)), (seat.Launch, seat.Session));
        }
    }

    [Fact]
    public async Task A_refused_resume_with_no_text_stores_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        first.Views.Launches.Add(Running(asked) with { Id = LaunchId.From("LCH-" + new string('b', 32)), SessionId = SessionId.From(Third), Sequence = 2 });

        var refused = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal("SND-WAKE-001", refused.Error.Code);
        Assert.Null((await w.Wakes.Find(Second, Token)).Value);
        Assert.DoesNotContain("Your message is kept", refused.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("acme/app#4", null)]
    [InlineData(null, "acme/app:fix/a-button")]
    public async Task The_first_message_sends_the_agent_to_the_cards_own_work(string? pr, string? branch)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w, pr: pr);
        if (branch is not null)
        {
            _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Branch, branch), Token);
        }

        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        var say = Assert.Single(await Requests(w)).Say;
        Assert.Contains("Before anything else, check out", say, StringComparison.Ordinal);
        Assert.Contains(pr ?? "fix/a-button", say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_public_event_of_a_start_leaves_out_what_the_agent_is_told()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await (await Never.Start(w, notes: "Blue, please")).Waker().Handle(Wake(First, text: Typed), Token);
        var row = (await w.Ledger.ReadAfter(0, 1000, Token)).Value.Single(static e => string.Equals(e.Envelope.Type, EventTypes.ItemOpenRequested, StringComparison.Ordinal));

        var shown = PublicEvents.For(row, SindriJson.CreateOptions(), new PassThroughScrubber(), includeNonPublic: false).Value!;

        var payload = shown.Payload.GetRawText();
        Assert.Contains("launchId", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("Blue, please", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("\"brief\"", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("\"say\"", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("\"carries\"", payload, StringComparison.Ordinal);
    }

    private static LaunchRow Failed(ItemOpenRequested asked) =>
        Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, State = LaunchState.Failed, Code = "SND-LAUNCH-004", SessionId = null, Ended = null };

    private static LaunchRow Running(ItemOpenRequested asked) => Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Ended = null };

    [Theory]
    [InlineData("acme/app#4", null, "app")]
    [InlineData(null, "acme/app", "app")]
    [InlineData("acme/app#4", "acme/web", "app")]
    [InlineData(null, "acme/web", "web")]
    public async Task The_repo_is_the_cards_and_else_the_boards(string? pr, string? board, string repo)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w, pr: pr, boardRepo: board)).Waker();

        var told = await waker.Handle(Wake(First, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal((RepoName?)RepoName.From(repo), Assert.Single(await Items(w)).Repo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("acme/elsewhere")]
    public async Task A_card_without_a_repo_is_refused_with_SND_WAKE_017(string? board)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w, boardRepo: board)).Waker();

        var refused = await waker.Handle(Wake(First), Token);
        var named = await waker.Handle(Wake(Second) with { Repo = "web" }, Token);

        Assert.Equal("SND-WAKE-017", refused.Error.Code);
        Assert.False(Kept(refused.Error));
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
        Assert.True(named.IsSuccess, named.IsError ? named.Error.Message : null);
        Assert.Equal((RepoName?)RepoName.From("web"), Assert.Single(await Items(w)).Repo);
    }

    [Theory]
    [InlineData("acme/elsewhere#4", null, "web", "web")]
    [InlineData(null, "acme/elsewhere", "web", "web")]
    [InlineData("acme/elsewhere#4", "acme/app", "web", "web")]
    [InlineData("acme/app#4", null, "web", "app")]
    public async Task A_named_repo_wins_only_over_one_that_is_not_on_this_computer(string? pr, string? board, string named, string repo)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w, pr: pr, boardRepo: board)).Waker();

        var told = await waker.Handle(Wake(First, text: string.Empty) with { Repo = named }, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal((RepoName?)RepoName.From(repo), Assert.Single(await Items(w)).Repo);
    }

    [Fact]
    public async Task The_paired_phone_starts_one_too()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("phone"));

        var told = await (await Never.Start(w)).Waker().Handle(Wake(First, "phone"), Token);

        Assert.Equal("started", told.Value.Outcome);
    }

    [Theory]
    [InlineData("mate", "mate")]
    [InlineData("workflow", "workflow")]
    [InlineData("workflow", "pr-event")]
    public async Task Nobody_but_the_owner_and_the_phone_starts_a_first_agent(string who, string source)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller(who));
        var waker = (await Never.Start(w)).Waker();

        var refused = await waker.Handle(Wake(First, source, key: string.Equals(source, "pr-event", StringComparison.Ordinal) ? "ci_failed:abc" : null), Token);

        Assert.Equal("SND-WAKE-099", refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Empty(await Items(w));
    }

    [Fact]
    public async Task An_agent_session_starts_one_and_its_text_is_never_the_owners()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("session"));
        var waker = (await Never.Start(w)).Waker();

        var told = await waker.Handle(Wake(First, "mate"), Token);
        var again = await waker.Handle(Wake(First, "mate"), Token);

        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("started", "started", asked.Launch.Value), (told.Value.Outcome, again.Value.Outcome, again.Value.Launch));
        Assert.Contains("[From session:", asked.Say, StringComparison.Ordinal);
        Assert.DoesNotContain("The owner adds", asked.Say, StringComparison.Ordinal);
        Assert.StartsWith("session:", (await w.Wakes.Find(First, Token)).Value!.Actor, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_agent_session_never_speaks_as_the_owner_to_start_one()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("session"));

        var refused = await (await Never.Start(w)).Waker().Handle(Wake(First, "owner"), Token);

        Assert.Equal("SND-WAKE-012", refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task An_agent_session_writes_nothing_to_another_cards_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("session"));
        var waker = (await Never.Start(w)).Waker();
        _ = await waker.Handle(Wake(First, "mate"), Token);

        var refused = await waker.Handle(Wake(Second, "mate"), Token);

        Assert.Equal("SND-WAKE-007", refused.Error.Code);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task The_work_item_of_one_of_the_cards_runs_is_used_and_no_second_one_made()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w, boardRepo: null);
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "succeeded", Error: null, KnownInstants.Epoch, EndedAt: KnownInstants.Epoch, LastNodeId: null, ItemId: A.FirstItemId, Sequence: 1));
        first.Views.Items.Add(Work(A.FirstItemId, "web"));

        var told = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(A.FirstItemId, Assert.Single(await Requests(w)).Item);
        Assert.Empty(await Items(w));
    }

    [Fact]
    public async Task No_second_agent_starts_beside_a_session_on_the_cards_work_item()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "succeeded", Error: null, KnownInstants.Epoch, EndedAt: KnownInstants.Epoch, LastNodeId: null, ItemId: A.FirstItemId, Sequence: 1));
        first.Views.Items.Add(Work(A.FirstItemId, "app"));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Ended = null });

        var refused = await first.Waker().Handle(Wake(First), Token);

        Assert.Equal("SND-LAUNCH-008", refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
    }

    [Fact]
    public async Task A_first_agent_that_ended_as_idle_is_stopped_and_resumed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });

        var told = await waker.Handle(Wake(Second), Token);

        Assert.Equal("resumed", told.Value.Outcome);
        Assert.Equal([asked.Launch], w.Launcher.Stops);
        Assert.Equal(asked.Launch, (await Requests(w))[1].Resumes);
    }

    [Fact]
    public async Task A_wake_starts_the_agent_of_a_card_once()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();

        var both = await Task.WhenAll(
            Task.Run(async () => await waker.Handle(Wake(First, text: string.Empty), Token), Token),
            Task.Run(async () => await waker.Handle(Wake(Second, text: string.Empty), Token), Token));

        var asked = Assert.Single(await Requests(w));
        var session = "claude-code/" + LaunchSessionName.For(asked.Launch);
        Assert.All(both, one => Assert.Equal(("started", "mate", session), (one.Value.Outcome, one.Value.Occupant, one.Value.Session)));
        _ = Assert.Single(first.Cards.Linked);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task The_agent_is_told_its_card_and_may_commit_and_push()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        _ = await (await Never.Start(w)).Waker().Handle(Wake(First, text: string.Empty), Token);

        var brief = Assert.Single(await Requests(w)).Brief;
        Assert.Contains("board card " + _card.Value, brief, StringComparison.Ordinal);
        Assert.Contains("board_card_get", brief, StringComparison.Ordinal);
        Assert.Contains("you may edit, commit, push and open a pull request", brief, StringComparison.Ordinal);
        Assert.Contains("Push your branch under its own name.", brief, StringComparison.Ordinal);
        Assert.DoesNotContain("Write nothing", brief, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_card_without_an_agent_starts_the_profiles_workflow_agent_target()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        _ = await (await Never.Start(w, agent: AgentId.From("codex"))).Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.Equal("codex", Assert.Single(await Requests(w)).Target.Value);
        Assert.Empty(await Details(w));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Without_a_ready_claude_code_nothing_starts(bool installed, bool signedIn)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        (first.Checks.Installed, first.Checks.SignedIn) = (installed, signedIn);

        var refused = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.Equal("SND-WAKE-009", refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Empty(await Items(w));
        Assert.Empty(first.Cards.Linked);
    }

    [Fact]
    public async Task The_seat_of_a_card_without_an_agent_lists_the_agents_to_choose_from()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Cards.Card = first.Cards.Card with { Agent = "codex" };

        _ = first.Waker();

        var seat = (await first.Seat()).Value;

        Assert.Equal(
            [new CardSeatChoice(AgentId.From("antigravity"), "Antigravity", Picked: false), new CardSeatChoice(AgentId.From("claude-code"), "Claude Code", Picked: false), new CardSeatChoice(AgentId.From("codex"), "Codex", Picked: true)],
            seat.Choices);
    }

    // why: the mark in the list and a start with nothing chosen read one rule, CardAgents.Of
    [Theory]
    [InlineData(null, null, "claude-code")]
    [InlineData(null, "codex", "codex")]
    [InlineData("codex", null, "codex")]
    [InlineData("antigravity", "codex", "antigravity")]
    public async Task A_start_with_nothing_chosen_takes_the_marked_agent(string? cards, string? profileTarget, string expected)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w, agent: profileTarget is null ? null : AgentId.From(profileTarget));
        first.Cards.Card = first.Cards.Card with { Agent = cards };
        var waker = first.Waker();
        var marked = (await first.Seat()).Value.Choices!.Single(static c => c.Picked).Id;

        _ = await waker.Handle(Wake(First, text: string.Empty), Token);

        Assert.Equal(expected, marked.Value);
        Assert.Equal(marked, Assert.Single(await Requests(w)).Target);
    }

    [Theory]
    [InlineData(false, true, "not installed")]
    [InlineData(true, false, "not signed in")]
    public async Task An_agent_that_is_not_ready_is_listed_with_the_reason(bool installed, bool signedIn, string missing)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        (first.Checks.Installed, first.Checks.SignedIn) = (installed, signedIn);

        _ = first.Waker();

        var seat = (await first.Seat()).Value;

        Assert.All(seat.Choices!, choice => Assert.Equal(missing, choice.Missing));
    }

    [Theory]
    [InlineData(SessionEndReason.Exit)]
    [InlineData(SessionEndReason.Limit)]
    [InlineData(SessionEndReason.Interrupted)]
    public async Task A_card_whose_agent_ended_without_a_conversation_gets_a_new_one(SessionEndReason reason)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(reason) with { Id = asked.Launch, Item = asked.Item, SessionId = null });

        var again = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        var second = (await Requests(w))[1];
        Assert.Equal(("started", "new", second.Launch.Value), (again.Value.Outcome, again.Value.Conversation, again.Value.Launch));
        Assert.Contains($"sindri/open/{asked.Launch.Value}/work", second.Say, StringComparison.Ordinal);
        Assert.Equal(asked.Item, second.Item);
        _ = Assert.Single(await Items(w));
    }

    [Fact]
    public async Task Start_resumes_the_conversation_of_an_ended_agent_and_types_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        var one = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var two = await waker.Handle(Wake(Third, text: string.Empty), Token);
        var again = await waker.Handle(Wake(Second, text: string.Empty), Token);

        var resumed = (await Requests(w))[1];
        Assert.Equal((LaunchMode.Resume, (LaunchId?)asked.Launch, asked.Item), (resumed.Mode, resumed.Resumes, resumed.Item));
        Assert.All([one, two, again], told => Assert.Equal(("resumed", "same", resumed.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch)));
        Assert.Equal("claude-code/" + LaunchSessionName.For(resumed.Launch), first.Cards.Linked[^1].Reference);
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_repo_sent_over_http_is_used()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var sent = $$"""{"requestId":"{{First}}","card":"{{_card.Value}}","source":"owner","repo":"web"}""";

        var request = AwJson.Deserialize<WakeCardAgentRequest>(System.Text.Encoding.UTF8.GetBytes(sent), SindriJson.CreateOptions()).Value;
        var told = await (await Never.Start(w, boardRepo: null)).Waker().Handle(request, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal((RepoName?)RepoName.From("web"), Assert.Single(await Items(w)).Repo);
    }

    [Fact]
    public async Task A_card_whose_conversation_a_resume_could_not_find_gets_a_new_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, State = LaunchState.Failed, Code = SindriErrors.LaunchNoSession.Code, SessionId = null, Ended = null, Sequence = 2 });

        var again = await waker.Handle(Wake(Third, text: Typed), Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        var second = (await Requests(w))[2];
        Assert.Equal(("started", "new", second.Launch.Value), (again.Value.Outcome, again.Value.Conversation, again.Value.Launch));
        Assert.Equal(LaunchMode.Open, second.Mode);
        Assert.EndsWith(Typed, second.Say, StringComparison.Ordinal);
    }

    private static ItemRow Work(ItemId id, string repo) => new(id, "Add a button", RepoName.From(repo), ItemState.New, Step: null, Version: 1, "human:thor",
        KnownInstants.Epoch, KnownInstants.Epoch, KnownInstants.Epoch, Link: null, Alias: null, Body: null, WaitingOn: null, Instance: null, Owner: null, Sequence: 1);

    [Fact]
    public async Task A_hands_off_card_starts_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await (await Never.Start(w, handsOff: true)).Waker().Handle(Wake(First), Token);

        Assert.Equal("SND-BOARD-003", refused.Error.Code);
        Assert.Empty(await Items(w));
    }

    [Fact]
    public async Task A_card_with_an_open_run_starts_nothing_beside_it()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "running", Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: null, ItemId: null, Sequence: 1));

        var refused = await first.Waker().Handle(Wake(First), Token);

        Assert.Equal("SND-WAKE-099", refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task A_failed_launch_leaves_the_card_startable()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, State = LaunchState.Failed, Code = "SND-LAUNCH-004", SessionId = null, Ended = null });

        var again = await waker.Handle(Wake(Second), Token);

        var second = (await Requests(w))[1];
        Assert.Equal(("started", second.Launch.Value), (again.Value.Outcome, again.Value.Launch));
        Assert.NotEqual(asked.Launch, second.Launch);
        Assert.Equal(asked.Item, second.Item);
        _ = Assert.Single(await Items(w));
    }

    private static async Task<IReadOnlyList<ItemCreated>> Items(World w) =>
    [
        .. (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.ItemCreated, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<ItemCreated>(e).Value),
    ];

    /// <summary>A card with no link and no run, on a board, on a computer with the repos 'app' (acme/app) and 'web' (acme/web).</summary>
    private sealed class Never
    {
        private Never(World world, NeverViews views, NeverCards cards, bool handsOff)
        {
            World = world;
            Views = views;
            Cards = cards;
            HandsOff = handsOff;
        }

        public NeverViews Views { get; }

        public NeverCards Cards { get; }

        /// <summary>The runs a resume reads a step's settings from.</summary>
        public InMemoryWorkflowRunStore? StepRuns { get; set; }

        /// <summary>An override run store for failure tests.</summary>
        public IWorkflowRunStore? StepRunStore { get; set; }

        /// <summary>The revisions of those runs.</summary>
        public InMemoryWorkflowStore? StepWorkflows { get; set; }

        /// <summary>Extra catalog entries for agent-resume tests.</summary>
        public List<AgentEntry> ExtraAgents { get; } = [];

        public FakeStartChecks Checks { get; } = new();

        public FakeModelCatalog Models { get; } = DefaultModels();

        private static FakeModelCatalog DefaultModels() => new FakeModelCatalog()
            .With(AgentId.From("claude-code"),
                new ModelFacts("haiku", "Haiku", ModelSource.Catalog, 0) { Efforts = EffortLevels.Claude },
                new ModelFacts("sonnet", "Sonnet", ModelSource.Catalog, 1) { Efforts = EffortLevels.Claude },
                new ModelFacts("opus", "Opus", ModelSource.Catalog, 2) { Efforts = EffortLevels.Claude })
            .With(AgentId.From("codex"),
                new ModelFacts("gpt-5.4-mini", "GPT-5.4 Mini", ModelSource.Discovered, 0) { Efforts = ["low", "medium", "high"], DefaultEffort = "medium" },
                new ModelFacts("gpt-5.4", "GPT-5.4", ModelSource.Discovered, 1) { Efforts = ["low", "medium", "high", "xhigh"], DefaultEffort = "medium" })
            .With(AgentId.From("antigravity"),
                new ModelFacts("gemini-flash", "Gemini Flash", ModelSource.Discovered, 0) { Efforts = EffortLevels.Antigravity },
                new ModelFacts("gemini-pro", "Gemini Pro", ModelSource.Discovered, 1) { Efforts = EffortLevels.Antigravity });

        /// <summary>The outputs the card's skills reported.</summary>
        public Dictionary<string, string> Outputs { get; } = new(StringComparer.Ordinal);

        /// <summary>The redaction a column's line goes through.</summary>
        public ITextScrubber Scrubber { get; set; } = new PassThroughScrubber();

        internal FakeCardAutomationGate Gate { get; } = new();

        public CardWakeDelivery Delivery { get; private set; } = null!;

        /// <summary>What the transcripts say, by the agent's session id.</summary>
        public Dictionary<string, AgentConversation> Said { get; } = new(StringComparer.Ordinal);

        /// <summary>What each agent has spent today.</summary>
        public FixedLaunchSpend Spend { get; } = new();

        /// <summary>The figures of what is left of each agent.</summary>
        public List<ProviderUsageLimit> Left { get; } = [];

        /// <summary>Live terminal pane tails by launch id, for proxy-outage limit tests.</summary>
        public Dictionary<LaunchId, string> PaneTails { get; } = [];

        public CardSeatChoices Seats { get; private set; } = null!;

        public FakeTranscripts Transcripts { get; } = new();

        internal InMemorySessionSnapshot Snapshot { get; } = new();

        private World World { get; }

        private bool HandsOff { get; }

        /// <summary>A finished scan of the sessions, with the session of one launch or none.</summary>
        public void Scan(LaunchId? there) => Snapshot.Publish(new SessionSnapshot(
            there is { } launch ? [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(EndedConversation)), 4, 1, SessionState.Idle, StateSource.None, World.Slice.Clock.GetUtcNow()) { LaunchId = launch }] : [],
            [], [], World.Slice.Clock.GetUtcNow()));

        /// <summary>A scan that could not see every session.</summary>
        public void Broken(SessionProblem problem) => Snapshot.Publish(new SessionSnapshot([], [], [problem], World.Slice.Clock.GetUtcNow()));

        public CancelCardWakeService Canceller() => new(World.Wakes, World.Slice.Callers, new FakeCardAutomationGate(), Live);

        public CardLiveAgent Live { get; private set; } = null!;

        public SaidBrief Briefs { get; } = new();

        public CardBriefing Briefing { get; private set; } = null!;

        public CardStepSeats Taken { get; private set; } = null!;

        public CardSeatHolder Holder { get; private set; } = null!;

        public InMemoryWorkflowRunStore WorkflowRuns { get; private set; } = null!;

        /// <summary>What the delivery remembers, the same for each waker as in one process.</summary>
        public CardWakeTurns? Turns { get; set; }

        /// <summary>The limit on agents at a time; none unless a test sets it.</summary>
        public AgentWipLimiter? Slots { get; set; }

        public BoardWakeMessenger Messenger { get; private set; } = null!;

        public CardOwnAgents Own { get; private set; } = null!;

        public CardAgentProof Proof { get; private set; } = null!;

        public CardReplyReader Reader { get; private set; } = null!;

        public async Task<CardReplyState> Replies() => (await Reader.Read((await Cards.Get(_card, Token)).Value!, before: null, limit: 25, Token)).Value.State;

        public async Task<Result<CardAgentSeat>> Seat() => await Seats.Read((await Cards.Get(_card, Token)).Value!, Token);

        public static async Task<Never> Start(World w, string title = "Add a button", string? notes = null, string? pr = null, string? boardRepo = "acme/app", bool handsOff = false, AgentId? agent = null)
        {
            var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [new RepoEntry("app", "/src/app"), new RepoEntry("web", "/src/web")])
            {
                Workflow = agent is { } chosen ? new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: chosen)) : null,
            }).Value;
            _ = await w.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
            var card = new BoardCardRow(_card, BoardId.From("brd-1"), "Todo", title, IssueKey: null, pr, handsOff, Version: 1, KnownInstants.Epoch) { Notes = notes };
            var views = new NeverViews(new BoardRow(BoardId.From("brd-1"), "Board", ["Todo"], boardRepo, KnownInstants.Epoch));
            return new Never(w, views, new NeverCards(card), handsOff);
        }

        public Skills Skilled { get; } = new();

        /// <summary>What the order sees. Antigravity is not installed there, so a plain start takes Claude Code, the agent most of these tests are about.</summary>
        public FakeStartChecks Order { get; } = new() { Unavailable = { "antigravity" } };

        public ColumnSkills Columns(ICardLiveAgent? live = null)
        {
            var waker = Parts();
            var repos = new BoardRepos(World.Slice.Profiles, Tree(), World.Slice.Clock, new DefaultBoardsSeen(), UseKey.Picker(World.Slice.Profiles, Order));
            var line = new ColumnSkillLine(new Reported(Outputs), Skilled, Views, repos, new CardFirstPlace(Views, repos, new OpenRequests(World.Slice.Clock), World.Slice.Clock), Scrubber, World.Files);
            return new ColumnSkills(Cards, Gate, World.Wakes, live ?? waker.Live, waker.Lines, line);
        }

        public void Move(string column)
        {
            Cards.Card = Cards.Card with { Column = column };
            Cards.Moves.Add(new BoardCardHistoryRow(Cards.Card.Id, Cards.Card.Board, 100 + Cards.Moves.Count, KnownInstants.Epoch, "human:thor", BoardCardChange.Moved) { Column = column });
            Gate.Put(Cards.Card);
        }

        public void HandOff()
        {
            Cards.Card = Cards.Card with { HandsOff = true };
            Gate.Put(Cards.Card);
        }

        private static FakeRepoScanTree Tree() => new FakeRepoScanTree().Checkout("/src/app", "git@github.com:acme/app.git").Checkout("/src/web", "git@github.com:acme/web.git");

        private CardAgentSwitch Swap(
            CardFirstLook look, CardFirstAgent first, CardAgentProof proof, CardWakeTurns turns, CardSwitchAuto auto)
        {
            var rest = new CardAgentRest(proof, World.Wakes, World.Files, Snapshot, new CardWakeMessages(World.Wakes, turns), World.Terminals);
            return new CardAgentSwitch(
                new CardSwitchSeat(Views, World.Ledger, new CaughtUp(), auto.Own, proof, look, World.Wakes),
                new CardSwitchStop(rest, World.Launcher, World.Files, Warnings),
                new LaunchTakeovers(Views, new LedgerGraphLaunchRuns(World.LedgerReader, World.Slice.Events), World.Slice.Profiles, World.Folders),
                first,
                new CardHandoff(new Transcripts(Said), new OnTopic()),
                auto);
        }

        private CardSwitchWarnings Warnings { get; } = new();

        public WakeCardAgentService Waker() => Parts().Waker;

        public CardLiveAgent Teller() => Parts().Live;

        private (WakeCardAgentService Waker, CardLiveAgent Live, CardColumnLines Lines) Parts()
        {
            var gate = Gate;
            gate.Put(Cards.Card with { HandsOff = HandsOff || Cards.Card.HandsOff });
            var slice = World.Slice;
            var opening = new OpenRequests(slice.Clock);
            WorkflowRuns ??= new InMemoryWorkflowRunStore(slice.Clock);
            var targets = new CardReplyTargets(Views, WorkflowRuns, World.LedgerReader, slice.Events, World.Terminal, World.Files);
            var picker = UseKey.Picker(slice.Profiles, Order);
            var repos = new BoardRepos(slice.Profiles, Tree(), slice.Clock, new DefaultBoardsSeen(), picker);
            var catalog = new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity with { Resume = ["{bin}", "--conversation", "{sessionId}"] }, .. ExtraAgents]);
            var proof = new CardAgentProof(slice.Clock, Snapshot, Transcripts, catalog, World.Files, Views);
            var look = new CardFirstLook(Views, World.Ledger, slice.Events, proof, picker);
            var readiness = new CardFirstReadiness(catalog, Checks, new DefaultCardMateBrief(Cards), Models, new CardAgentUsage(Left.Select(static l => new Figure(l)), Spend, slice.Profiles, slice.Clock), picker);
            var briefing = Briefing = new CardBriefing(Briefs, targets, World.Files, new CardBriefRecords(World.Ledger, slice.Events, slice.Held, Microsoft.Extensions.Logging.Abstractions.NullLogger<CardBriefRecords>.Instance), Cards, new PassThroughScrubber(), Microsoft.Extensions.Logging.Abstractions.NullLogger<CardBriefing>.Instance);
            var first = new CardFirstAgent(look, new CardFirstPlace(Views, repos, opening, slice.Clock),
                readiness,
                new CardFirstRequest(World.Ledger, slice.Events, slice.Held, opening, briefing), Cards, World.Wakes, World.OldWith(proof));
            var resume = new CardAgentResume(Views, World.Ledger, slice.Events, slice.Held, opening, Cards, World.OldWith(proof));
            var turns = Turns ??= new CardWakeTurns(slice.Clock);
            Taken ??= new CardStepSeats(World.Slice.Clock);
            Holder = new CardSeatHolder(Taken, Views, WorkflowRuns, proof);
            var held = new CardResumeGate(Views, slice.Profiles, StepRunStore ?? (StepRuns ??= new InMemoryWorkflowRunStore(slice.Clock)), StepWorkflows ??= new InMemoryWorkflowStore(slice.Clock), World.Folders);
            var history = new CardWakeHistory(World.Ledger, slice.Events, new PassThroughScrubber(), slice.Held);
            var own = new CardOwnAgents(Views, World.Ledger);
            var auto = new CardSwitchAuto(Views, World.Ledger, slice.Events, Cards, Gate, World.Wakes, history, resume, own, proof, readiness, World.Files, slice.Profiles, new PassThroughScrubber(), Terminal: new PaneTail(PaneTails));
            var swap = Swap(look, first, proof, turns, auto);
            var starts = new CardAgentStarts(resume, World.Wakes, new PassThroughScrubber(), first, held, new CardStartPlaces(Holder, Slots), swap);
            var ports = new CardWakePorts(World.Wakes, history, Cards, World.Files, new CardTerminal(World.Terminal, targets), briefing, swap);
            var rule = new CardColumnRule(Views, new ColumnSkillLine(new Reported(Outputs), Skilled, Views, repos, new CardFirstPlace(Views, repos, new OpenRequests(slice.Clock), slice.Clock), Scrubber, World.Files), World.Ledger, slice.Events, slice.Held);
            var lines = new CardColumnLines(Gate, new CardHistoryEntries(), ports, Views, rule, picker, new CardColumnStarts(targets, starts, turns));
            var delivery = new CardWakeDelivery(ports, targets, turns, slice.Clock, new CardOpenedMessages(look, World.Wakes), lines);
            Delivery = delivery;
            Reader = new CardReplyReader(new BoardReplyHistory(new OneLaunch()), new NoCardReplies(), targets, Views, new SaidNothing(), World.Wakes, look);
            Seats = new CardSeatChoices(new CardSeats(targets, World.Wakes, Views, World.Files, resume, new CardSeatNotes(resume, new PassThroughScrubber(), held), look), catalog, Checks, picker);
            var live = new CardLiveAgent(targets, World.Wakes, delivery, Views, World.Files, new PassThroughScrubber(), starts);
            Live = live;
            Proof = proof;
            Own = own;
            Messenger = new BoardWakeMessenger(Cards, live, slice.Callers, Own, proof, World.Wakes, history);
            return (new WakeCardAgentService(Cards, gate, World.Wakes, new WakeRights(slice.Callers, live), live), live, lines);
        }
    }

    [Fact]
    public async Task A_card_asks_for_no_window_at_its_first_start_and_at_a_resume()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal([(LaunchMode.Open, true), (LaunchMode.Resume, true)], (await Requests(w)).Select(static r => (r.Mode, r.NoViewer)));
        Assert.All(await Requests(w), static r => Assert.True(r.CardKnown));
    }

    // why: a step's time limit holds for an agent that comes back to take a message, and not for one a person asked back with Resume
    [Theory]
    [InlineData("owner", "", false)]   // the card's Resume press
    [InlineData("owner", "second words", true)]
    [InlineData("mate", "", true)]     // an agent session presses nothing
    public async Task A_resume_says_whether_it_is_for_a_message(string source, string text, bool forMessage)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });

        _ = await waker.Handle(Wake(Second, source, text), Token);

        var resumed = Assert.Single(await Requests(w), static r => r.Mode == LaunchMode.Resume);
        Assert.Equal(forMessage, resumed.ForMessage);
    }

    private sealed class Figure(ProviderUsageLimit limit) : IUsageLimitReader
    {
        public ProviderUsageLimit Read() => limit;
    }

    private sealed class PaneTail(Dictionary<LaunchId, string> tails) : ILaunchTerminal
    {
        public ValueTask<string?> Tail(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(tails.GetValueOrDefault(launch));
    }

    private sealed class Transcripts(Dictionary<string, AgentConversation> said) : IAgentConversations
    {
        public ValueTask<AgentConversation?> Read(string agentSession, AgentId? agent, CancellationToken cancellationToken) => ValueTask.FromResult(said.GetValueOrDefault(agentSession));
    }

    /// <summary>The views of these tests are always up to date.</summary>
    private sealed class CaughtUp : IProjectorStatus
    {
        public ViewsStatus Current => throw new NotSupportedException();

        public ValueTask<Result<Unit>> WaitFor(long sequence, TimeSpan limit, CancellationToken cancellationToken) => ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <summary>Each worktree is on the branch 'topic', which was pushed.</summary>
    private sealed class OnTopic : IBranchTips
    {
        public ValueTask<string?> Tip(string checkout, string branch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> Current(string checkout, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("topic");

        public ValueTask<string?> Pushed(string checkout, string branch, CancellationToken cancellationToken) => ValueTask.FromResult(string.Equals(branch, "topic", StringComparison.Ordinal) ? new string('a', 40) : null);

        public ValueTask<bool> Contains(string checkout, string tip, string ancestor, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<bool> OnRemoteBranch(string checkout, string sha, string branch, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Reported(Dictionary<string, string> outputs) : ICardSkillOutputs
    {
        public ValueTask<Result<string?>> Find(BoardCardId card, string output, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(outputs.GetValueOrDefault(output)));
    }

    /// <summary>The one card; a link it is given shows on it at the next read.</summary>
    private sealed class NeverCards(BoardCardRow card) : IBoardCards
    {
        public BoardCardRow Card { get; set; } = card;

        public List<BoardCardHistoryRow> Moves { get; } = [];

        public List<BoardCardLinking> Linked { get; } = [];

        /// <summary>Who wrote the links, as the history says.</summary>
        public string Actor { get; set; } = "human:thor";

        /// <summary>The call stops right after its link is written.</summary>
        public bool Stops { get; set; }

        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId id, CancellationToken cancellationToken)
        {
            var lines = Linked.Select((l, i) => new BoardCardHistoryRow(Card.Id, Card.Board, i + 1, KnownInstants.Epoch, Actor, BoardCardChange.Linked, BoardCardTarget.Of(l.Kind, l.Reference)));
            return ValueTask.FromResult(Results.Success<BoardCardDetail?>(BoardCardDetail.Of(Card, lines.Concat(Moves))));
        }

        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken)
        {
            if (!Linked.Exists(l => l.Kind == link.Kind && string.Equals(l.Reference, link.Reference, StringComparison.Ordinal)))
            {
                Linked.Add(link);
            }

            return Stops ? throw new OperationCanceledException("Sindri stopped") : ValueTask.FromResult(Results.Success<BoardCardWritten>(null!));
        }

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>The board, the launches a test adds and the workflow runs it adds.</summary>
    private sealed class NeverViews(BoardRow board) : IViewReader
    {
        public List<LaunchRow> Launches { get; } = [];

        public List<WorkflowRunRow> Runs { get; } = [];

        public List<ItemRow> Items { get; } = [];

        public List<BoardBindingRow> Bindings { get; } = [];

        /// <summary>The card's row, for the finish of a column's skill, which reads it from the view.</summary>
        public List<BoardCardRow> CardRows { get; } = [];

        private IEnumerable<object> All => [board, .. Launches, .. Runs, .. Items, .. Bindings, .. CardRows];

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. All.OfType<TRow>()]));

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success(All.OfType<TRow>().FirstOrDefault(r => r is not LaunchRow launch || string.Equals(launch.Id.Value, key, StringComparison.Ordinal))));

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Runs.Count}")));

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

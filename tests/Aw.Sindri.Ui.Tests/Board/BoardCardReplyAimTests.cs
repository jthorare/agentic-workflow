using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A typed reply goes to the agent the person saw, or waits for a second press (issue 5942).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardReplyAimTests
{
    private const string Another = "Another agent works on this card now. Check your text before you send it.";
    private const string TapAgain = "Not sent yet. Another agent works on this card now. Press Send again to send your text to it.";
    private const string ToTerminal = "Goes to the live agent terminal (one line).";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_first_send_after_the_agent_changed_sends_nothing_and_the_second_goes_to_the_new_one()
    {
        var hub = await Typed("agent-1");
        await Read(hub, "ready", "agent-2");
        Assert.Equal(Another, hub.ReplyStatusText);

        await hub.SendReply(Token);

        Assert.Empty(_server.SentReplies);
        Assert.Equal((TapAgain, "yes"), (hub.ReplyStatusText, hub.ReplyDraft));

        await hub.SendReply(Token);

        Assert.Equal("agent-2", Assert.Single(_server.SentReplies).ExpectedTarget);
    }

    [Fact]
    public async Task Text_typed_for_a_live_agent_is_not_queued_for_another_stopped_one_by_one_press()
    {
        var hub = await Typed("agent-1");
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("unavailable", "terminal", "wait-2", CanWait: true));
        await hub.LoadReplies(Token);

        await hub.SendReply(Token);

        Assert.Empty(_server.SentReplies);

        await hub.SendReply(Token);

        Assert.Equal("wait-2", Assert.Single(_server.SentReplies).ExpectedTarget);
    }

    [Fact]
    public async Task A_read_without_a_destination_is_no_change()
    {
        var hub = await Typed("agent-1");
        await Read(hub, "busy", target: null);
        await Read(hub, "ready", "agent-1");
        Assert.Equal(ToTerminal, hub.ReplyStatusText);

        await hub.SendReply(Token);

        Assert.Equal("agent-1", Assert.Single(_server.SentReplies).ExpectedTarget);
    }

    [Fact]
    public async Task Text_typed_while_the_destination_is_busy_is_meant_for_the_agent_seen_last()
    {
        var hub = await Typed("agent-1");
        hub.ReplyDraft = string.Empty;
        await Read(hub, "busy", target: null);
        hub.ReplyDraft = "yes";
        await Read(hub, "ready", "agent-2");

        await hub.SendReply(Token);

        Assert.Empty(_server.SentReplies);
    }

    [Fact]
    public async Task Text_typed_while_no_agent_ran_is_not_sent_to_one_that_starts_by_one_press()
    {
        var hub = await Typed(target: null);
        await Read(hub, "ready", "agent-1");
        Assert.Equal(Another, hub.ReplyStatusText);

        await hub.SendReply(Token);

        Assert.Empty(_server.SentReplies);
    }

    [Fact]
    public async Task A_question_with_choices_only_is_not_a_destination_the_person_saw()
    {
        var hub = await Typed("agent-1");
        hub.ReplyDraft = string.Empty;
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("ready", "question", "tok", Question: "Approve?", Choices: ["approve", "reject"]));
        await hub.LoadReplies(Token);
        await hub.ChooseReply(hub.ReplyChoices[0], Token);
        await Read(hub, "busy", target: null);
        hub.ReplyDraft = "yes";

        await Read(hub, "ready", "agent-1");
        Assert.Equal("Reply delivered.", hub.ReplyStatusText);   // the note of the pressed choice stays, with no warning about another agent

        await hub.SendReply(Token);

        Assert.Equal((2, "agent-1"), (_server.SentReplies.Count, _server.SentReplies[^1].ExpectedTarget));
    }

    [Fact]
    public async Task A_box_that_was_emptied_is_typed_for_the_agent_that_shows()
    {
        var hub = await Typed("agent-1");
        await Read(hub, "ready", "agent-2");
        hub.ReplyDraft = string.Empty;
        hub.ReplyDraft = "no";
        Assert.Equal(ToTerminal, hub.ReplyStatusText);

        await hub.SendReply(Token);

        Assert.Equal("agent-2", Assert.Single(_server.SentReplies).ExpectedTarget);
    }

    [Fact]
    public async Task The_agent_a_card_showed_is_still_known_after_another_card_was_open()
    {
        var hub = await Typed("agent-1", "crd_other");
        hub.ReplyDraft = string.Empty;
        hub.SelectCard(hub.Columns[0].Cards[1]);
        await Read(hub, "ready", "agent-9");
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("busy", "terminal"));
        hub.SelectCard(hub.Columns[0].Cards[0]);
        await hub.LoadReplies(Token);
        hub.ReplyDraft = "yes";
        await Read(hub, "ready", "agent-2");
        Assert.Equal(Another, hub.ReplyStatusText);

        await hub.SendReply(Token);

        Assert.Empty(_server.SentReplies);
    }

    [Fact]
    public async Task A_question_with_choices_only_shows_no_warning_about_the_box_it_hides()
    {
        var hub = await Typed("agent-1");
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("ready", "question", "tok", Question: "Approve?", Choices: ["approve", "reject"]));

        await hub.LoadReplies(Token);

        Assert.False(hub.ShowReplyInput);
        Assert.False(hub.CanSendReply);
        Assert.Equal("Answers the run's question.", hub.ReplyStatusText);
    }

    [Fact]
    public async Task The_ask_for_a_second_press_goes_when_the_agent_it_names_is_gone()
    {
        var hub = await Typed("agent-1");
        await Read(hub, "ready", "agent-2");
        await hub.SendReply(Token);
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("unavailable", Reason: "No agent of this card is running."));

        await hub.LoadReplies(Token);

        Assert.Equal("No agent of this card is running.", hub.ReplyStatusText);
    }

    [Fact]
    public async Task The_ask_for_a_second_press_goes_when_the_box_is_emptied()
    {
        var hub = await Typed("agent-1");
        await Read(hub, "ready", "agent-2");
        await hub.SendReply(Token);

        hub.ReplyDraft = string.Empty;
        hub.ReplyDraft = "no";

        Assert.Equal(ToTerminal, hub.ReplyStatusText);
    }

    [Fact]
    public async Task The_refusal_of_a_pressed_choice_shows_over_the_warning_about_the_box()
    {
        var hub = await Typed("agent-1");
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("ready", "question", "tok", Question: "Approve?", Choices: ["approve", "reject"], FreeText: true));
        await hub.LoadReplies(Token);
        _server.ReplyError = new Error("SND-CLI-003", ErrorKind.Invalid, "The run no longer takes this answer.");

        await hub.ChooseReply(hub.ReplyChoices[0], Token);

        Assert.Equal("The run no longer takes this answer.", hub.ReplyStatusText);

        await hub.SendReply(Token);

        _ = Assert.Single(_server.SentReplies);   // the typed text still waits for its second press
        Assert.Equal("Not sent yet. Another question waits on this card now. Press Send again to answer it with your text.", hub.ReplyStatusText);
    }

    [Fact]
    public async Task The_ask_for_a_second_press_does_not_hide_why_the_replies_did_not_load()
    {
        var hub = await Typed("agent-1", "crd_other");
        await Read(hub, "ready", "agent-2");
        await hub.SendReply(Token);
        hub.SelectCard(hub.Columns[0].Cards[1]);
        _server.CardRepliesError = new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri did not answer");

        hub.SelectCard(hub.Columns[0].Cards[0]);

        Assert.False(hub.CanSendReply);
        Assert.Equal("Couldn't load replies: Sindri did not answer", hub.ReplyStatusText);
    }

    [Fact]
    public async Task The_note_of_a_delivered_choice_does_not_hide_an_agent_that_took_over_later()
    {
        var hub = await Typed("agent-1");
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("ready", "question", "tok", Question: "Approve?", Choices: ["approve", "reject"], FreeText: true));
        await hub.LoadReplies(Token);
        await hub.ChooseReply(hub.ReplyChoices[0], Token);
        Assert.Equal("Reply delivered.", hub.ReplyStatusText);

        await Read(hub, "ready", "agent-2");

        Assert.Equal(Another, hub.ReplyStatusText);
    }

    [Fact]
    public async Task A_good_read_takes_the_load_failure_away_and_the_ask_shows_again()
    {
        var hub = await Typed("agent-1");
        await Read(hub, "ready", "agent-2");
        await hub.SendReply(Token);
        _server.CardRepliesError = new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri did not answer");
        await hub.LoadReplies(Token);
        Assert.Equal("Couldn't load replies: Sindri did not answer", hub.ReplyStatusText);

        _server.CardRepliesError = null;
        await hub.LoadReplies(Token);

        Assert.Equal(TapAgain, hub.ReplyStatusText);
    }

    private async Task<BoardHubViewModel> Typed(string? target, params string[] others)
    {
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        _server.SeedBoards(new ComposedBoardView(
            new BoardRowView("brd_1", "Board", ["To Do"], Repo: null),
            [BoardSamples.Card("crd_ask", "To Do", "Sign off the design"), .. others.Select(static id => BoardSamples.Card(id, "To Do", "Another card"))],
            [],
            LeftBehind: 0,
            BoardSamples.Github));
        await hub.Refresh(_url, Token);
        hub.SelectCard(hub.Columns[0].Cards[0]);
        await Read(hub, target is null ? "unavailable" : "ready", target);
        hub.ReplyDraft = "yes";
        return hub;
    }

    private async Task Read(BoardHubViewModel hub, string availability, string? target)
    {
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView(availability, "terminal", target));
        await hub.LoadReplies(Token);
    }
}

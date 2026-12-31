using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The line under the reply box is about the question shown, not about an answer given to an earlier one (issue 5916).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardReplyStatusTests
{
    private const string Delivered = "Reply delivered.";
    private const string Unsure = "Reply may not have been submitted. Check the agent's terminal.";
    private const string Answers = "Answers the run's question.";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_question_clears_the_delivered_note()
    {
        var hub = await Answered("delivered", "stage-a@1:1");

        await Show(hub, "stage-a@1:1", "tok-2");

        Assert.Equal(Answers, hub.ReplyStatusText);
    }

    [Fact]
    public async Task A_new_run_clears_the_delivered_note()
    {
        var hub = await Answered("delivered", "stage-a@1:1");

        await Show(hub, "stage-b@1:2", "tok-1");

        Assert.Equal(Answers, hub.ReplyStatusText);
    }

    [Fact]
    public async Task A_refresh_of_the_same_question_keeps_the_delivered_note()
    {
        var hub = await Answered("delivered", "stage-a@1:1");

        await Show(hub, "stage-a@1:1", "tok-1");

        Assert.Equal(Delivered, hub.ReplyStatusText);
    }

    [Fact]
    public async Task A_send_that_may_not_have_arrived_stays_until_the_person_acts()
    {
        var hub = await Answered("unknown", "stage-a@1:1");

        hub.ReplyDraft = string.Empty;   // text still in the box would be warned about, as it was typed for the first question (issue 5942)
        await Show(hub, "stage-b@1:2", "tok-2");

        Assert.Equal(Unsure, hub.ReplyStatusText);

        _server.ReplyOutcome = "delivered";
        hub.ReplyDraft = "again";
        await hub.SendReply(Token);
        Assert.Equal(Delivered, hub.ReplyStatusText);
    }

    [Fact]
    public async Task A_queued_reply_is_said_to_wait_and_the_box_is_emptied()
    {
        var hub = await Answered("delivered", "stage-a@1:1");
        _server.ReplyOutcome = "queued";
        hub.ReplyDraft = "later";

        await hub.SendReply(Token);

        Assert.Equal("Your message waits until the agent ends its turn. You can take it back.", hub.ReplyStatusText);
        Assert.Empty(hub.ReplyDraft);
        Assert.Equal(["queued"], _server.SentReplies[^1].Accepts);
    }

    [Fact]
    public async Task The_waiting_replies_show_in_their_order_and_one_is_taken_back()
    {
        var hub = await Answered("delivered", "stage-a@1:1");
        _server.CardReplies = _server.CardReplies with
        {
            Reply = new CardReplyStateView("unavailable", CanWait: true, Target: "tok-w",
                Waiting: [new CardReplyWaitingView("id-1", "Waiting.", "first", "owner"), new CardReplyWaitingView("id-2", "Waiting.", "second", "phone")]),
        };
        await hub.LoadReplies(Token);

        Assert.Equal(["You: first", "You, from your phone: second"], hub.WaitingReplies.Select(static r => r.Line), StringComparer.Ordinal);

        _server.TakenBackText = "second, in full";

        await hub.TakeBackReply(hub.WaitingReplies[1], Token);

        Assert.Equal(["id-2"], _server.TakenBack);
        Assert.Equal("That message was taken back.", hub.ReplyStatusText);
        Assert.Equal("second, in full", hub.ReplyDraft);
    }

    // why: a column's skill that didn't run must not look like it ran
    [Fact]
    public async Task A_columns_skill_that_waits_shows_as_the_columns()
    {
        var hub = await Answered("delivered", "stage-a@1:1");
        _server.CardReplies = _server.CardReplies with
        {
            Reply = new CardReplyStateView("unavailable", CanWait: true, Target: "tok-w",
                Waiting: [new CardReplyWaitingView("id-1", "Waiting to send.", "/prChampion 12", "column")]),
        };

        await hub.LoadReplies(Token);

        var row = Assert.Single(hub.WaitingReplies);
        Assert.Equal(("The column: /prChampion 12", "Waiting to send."), (row.Line, row.Note));
    }

    // The answer of a card whose agent ended and can't come back (issue 6694): nothing can be sent, and what waits is still there to take back.
    [Fact]
    public async Task A_waiting_reply_shows_and_is_taken_back_when_no_agent_runs()
    {
        const string note = "Waiting, no agent runs. You can take the message back.";
        const string reason = "No agent of this card is running.";
        var hub = await Answered("delivered", "stage-a@1:1");
        _server.CardReplies = _server.CardReplies with
        {
            Reply = new CardReplyStateView("unavailable", Reason: reason, Waiting: [new CardReplyWaitingView("id-1", note, "first", "owner")]),
        };
        await hub.LoadReplies(Token);

        var row = Assert.Single(hub.WaitingReplies);
        Assert.Equal(("You: first", note, true, false), (row.Line, row.Note, hub.HasWaitingReplies, hub.CanSendReply));

        await hub.TakeBackReply(row, Token);

        Assert.Equal(["id-1"], _server.TakenBack);
        Assert.Equal("That message was taken back.", hub.ReplyStatusText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_release_that_ends_after_the_card_was_left_says_nothing_on_the_next_one(bool refused)
    {
        _server.SeedBoards(BoardSamples.Board(
            [BoardSamples.Card("crd_one", "To Do", "Sign off the design"), BoardSamples.Card("crd_two", "To Do", "Trip planner dates")],
            [], leftBehind: 0, BoardSamples.Github));
        var uncertain = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("uncertain", PendingReplyId: "req_1", Reason: "A message may not have arrived."));
        var ready = new CardReplyDetailView(new CardReplyVersionView(5), [], new CardReplyStateView("ready", "terminal", "tok-2", FreeText: true));
        _server.ReadReplies = card => Task.FromResult<Result<CardReplyDetailView>>(string.Equals(card, "crd_one", StringComparison.Ordinal) ? uncertain : ready);
        _server.ReleaseError = refused ? new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri did not answer") : null;
        _server.ReleaseGate = new TaskCompletionSource();
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var cards = hub.Columns.SelectMany(static c => c.Cards).ToList();
        hub.SelectCard(cards.Single(static c => string.Equals(c.Id, "crd_one", StringComparison.Ordinal)));
        await hub.LoadReplies(Token);

        var releasing = hub.ReleaseReply(Token);
        hub.SelectCard(cards.Single(static c => string.Equals(c.Id, "crd_two", StringComparison.Ordinal)));
        await hub.LoadReplies(Token);
        var before = hub.ReplyStatusText;
        _server.ReleaseGate.SetResult();
        await releasing;

        Assert.Equal((before, "req_1"), (hub.ReplyStatusText, Assert.Single(_server.ReleasedReplies)));
    }

    private async Task<BoardHubViewModel> Answered(string outcome, string run)
    {
        _server.ReplyOutcome = outcome;
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        Serve(run, "tok-1");
        await hub.Refresh(_url, Token);
        hub.SelectCard(hub.Columns[0].Cards.Single());
        await hub.LoadReplies(Token);
        hub.ReplyDraft = "yes";
        await hub.SendReply(Token);
        Assert.Equal(string.Equals(outcome, "delivered", StringComparison.Ordinal) ? Delivered : Unsure, hub.ReplyStatusText);
        return hub;
    }

    private async Task Show(BoardHubViewModel hub, string run, string question)
    {
        Serve(run, question);
        await hub.Refresh(_url, Token);
        await hub.LoadReplies(Token);
    }

    private void Serve(string run, string question)
    {
        _server.SeedBoards(new ComposedBoardView(
            new BoardRowView("brd_1", "Board", ["To Do"], Repo: null),
            [
                BoardSamples.Card("crd_ask", "To Do", "Sign off the design") with
                {
                    LatestRun = new BoardCardRunSummaryView(run, "stage", "waiting", Error: null, BoardSamples.Noon) { WaitingQuestion = question },
                },
            ],
            [],
            LeftBehind: 0,
            BoardSamples.Github));
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("ready", "question", question, Question: question, FreeText: true));
    }
}

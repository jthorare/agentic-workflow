using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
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

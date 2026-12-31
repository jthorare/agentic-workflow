using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The card detail panel shows the question the run waits on and answers it with one click (issue 5813).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardReplyQuestionTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_question_shows_with_its_choices_and_a_click_sends_the_choice(bool freeText)
    {
        var server = new FakeSindriApi();
        server.SeedBoards(new ComposedBoardView(
            new BoardRowView("brd_1", "Board", ["To Do"], Repo: null),
            [BoardSamples.Card("crd_ask", "To Do", "Sign off the design")],
            [],
            LeftBehind: 0,
            BoardSamples.Github));
        server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [], new CardReplyStateView("ready", "question", "tok",
            Question: "Approve the design?", Choices: ["approve-build", "hold"], Observed: "Review passed.", Recommended: "approve-build", FreeText: freeText));
        var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        hub.SelectCard(hub.Columns[0].Cards.Single());
        await hub.LoadReplies(Token);

        Assert.Equal((true, "Approve the design?", "Review passed.", freeText), (hub.HasReplyQuestion, hub.ReplyQuestionText, hub.ReplyObservedText, hub.ShowReplyInput));
        Assert.Equal(["approve-build (recommended)", "hold"], hub.ReplyChoices.Select(static c => c.Label), StringComparer.Ordinal);

        await hub.ChooseReply(hub.ReplyChoices[0], Token);

        var sent = Assert.Single(server.SentReplies);
        Assert.Equal(("approve-build", "tok", 4L), (sent.Text, sent.ExpectedTarget, sent.ExpectedVersion));
    }
}

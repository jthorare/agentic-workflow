using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issues 5251 and 6351: a run's question that the card answers with its own buttons is not offered a second time as a decision.</summary>
[Lane(TestLane.Unit)]
public sealed class CardDecisionQuestionTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardHubViewModel> Selected(string decisionRun)
    {
        var served = JsonNode.Parse(GoldenFiles.Api("home-rows-id", "decision"))!;
        served["ask"]!["target"]!["run"] = decisionRun;
        _server.HomeRowAnswer = new RouteAnswer(HttpStatusCode.OK, served.ToJsonString());
        CardQuestionSamples.Serve(_server);
        var waiting = CardQuestionSamples.Waiting() with { Decisions = ["need:meta:default/q7"] };
        _server.SeedBoards(BoardSamples.Board([waiting], [], leftBehind: 0, BoardSamples.Github));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
        await hub.Refresh(_url, Token);
        hub.SelectCard(hub.Columns.SelectMany(static c => c.All).Single());
        return hub;
    }

    [Fact]
    public async Task The_question_on_the_cards_face_is_not_a_second_decision_in_the_panel()
    {
        using var hub = await Selected(CardQuestionSamples.Run);

        Assert.True(hub.SelectedCard?.HasAnswerChoices);
        Assert.False(hub.Decision.IsShown);
    }

    [Fact]
    public async Task A_decision_about_something_else_stays_in_the_panel()
    {
        using var hub = await Selected("other-flow@1:1");

        Assert.True(hub.Decision.IsShown);
    }

    [Fact]
    public async Task A_question_the_cards_face_no_longer_offers_is_in_the_panel()
    {
        using var hub = await Selected(CardQuestionSamples.Run);
        var moved = CardQuestionSamples.Waiting() with
        {
            Decisions = ["need:meta:default/q7"],
            LatestRun = new BoardCardRunSummaryView("card-build@1:4", "card-build", "running", Error: null, BoardSamples.Noon, EndedAt: null, WaitingQuestion: null),
        };
        _server.SeedBoards(BoardSamples.Board([moved], [], leftBehind: 0, BoardSamples.Github));

        await hub.Refresh(_url, Token);

        Assert.False(hub.SelectedCard?.HasAnswerChoices);
        Assert.True(hub.Decision.IsShown);
    }

    // why: the answered decision leaves the card on the next board read, and what the answer did must outlive that read
    [Fact]
    public async Task What_an_answer_did_outlives_the_board_read_that_drops_the_decision()
    {
        using var hub = await Selected("other-flow@1:1");
        hub.Decision.Pick(hub.Decision.Moves.Single(m => string.Equals(m.Action, "defer", StringComparison.Ordinal)));
        await hub.Decision.Confirm(Token);
        var did = hub.Decision.DoneText;
        _server.SeedBoards(BoardSamples.Board([CardQuestionSamples.Waiting()], [], leftBehind: 0, BoardSamples.Github));

        await hub.Refresh(_url, Token);

        Assert.NotEmpty(did);
        Assert.Empty(hub.SelectedCard!.DecisionIds);
        Assert.Equal((did, true), (hub.Decision.DoneText, hub.Decision.IsShown));
    }

    // why: the reply box and the decision's buttons must not both answer one question, and a decision about anything else must not take the box away
    [Theory]
    [InlineData("other-flow@1:1", "ask", null, false)]
    [InlineData("other-flow@1:2", "ask", null, true)]
    [InlineData("other-flow@1:1", "review", null, true)]
    [InlineData("other-flow@1:1", "ask", "Sindri can't answer this decision yet.", true)]
    public async Task The_reply_box_gives_way_only_to_a_decision_that_answers_the_same_question(string run, string node, string? cannot, bool box)
    {
        var served = JsonNode.Parse(GoldenFiles.Api("home-rows-id", "decision"))!;
        served["ask"]!["target"]!["run"] = run;
        served["ask"]!["target"]!["node"] = node;
        served["ask"]!["cannotAnswer"] = cannot;
        _server.HomeRowAnswer = new RouteAnswer(HttpStatusCode.OK, served.ToJsonString());
        var card = BoardSamples.Card("crd_1", "In Progress", "Plan the export") with { Decisions = ["need:meta:default/q7"] };
        _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github));
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(4), [],
            new CardReplyStateView("ready", "question", "tok", Question: "Which region?", FreeText: true, Run: "other-flow@1:1", Node: "ask"));
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
        await hub.Refresh(_url, Token);
        hub.SelectCard(hub.Columns.SelectMany(static c => c.All).Single());

        await hub.LoadReplies(Token);

        Assert.True(hub.Decision.IsShown);
        Assert.Equal(box, hub.ShowReply);
    }

    [Fact]
    public async Task The_session_read_follows_a_new_decision()
    {
        var clock = new FakeTimeProvider(BoardSamples.Noon);
        var busy = BoardSamples.Card("crd_1", "In Progress", "Plan the export", sessions: 1);
        _server.SeedBoards(BoardSamples.Board([busy], [], leftBehind: 0, BoardSamples.Github));
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: clock);
        await hub.Refresh(_url, Token);
        hub.SetShown(shown: true);
        await hub.CatchUp;
        hub.SelectCard(hub.Columns.SelectMany(static c => c.All).Single());
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        hub.Decision.PropertyChanged += (_, _) =>
        {
            if (hub.Decision.HasAsk)
            {
                _ = shown.TrySetResult();
            }
        };

        _server.SeedBoards(BoardSamples.Board([busy with { Decisions = ["need:meta:default/q7"] }], [], leftBehind: 0, BoardSamples.Github));
        clock.Advance(BoardHubViewModel.SessionReadEvery);

        await shown.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);
    }
}

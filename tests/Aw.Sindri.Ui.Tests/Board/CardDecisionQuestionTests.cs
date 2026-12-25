using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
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
}

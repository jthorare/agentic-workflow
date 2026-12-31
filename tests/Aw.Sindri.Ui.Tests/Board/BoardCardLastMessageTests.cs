using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6762: the open card offers what its run's agent step said last, once the step has ended.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardLastMessageTests : IDisposable
{
    private const string Run = "card-plan@1:3";
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly BoardHubViewModel _hub;

    public BoardCardLastMessageTests()
    {
        _hub = new(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
    }

    public void Dispose() => _hub.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void Say(string state, string? text = null, string run = Run) =>
        _server.StepMessageAnswers[run] = new RouteAnswer(HttpStatusCode.OK, JsonSerializer.Serialize(new { state, node = "plan", item = 0, title = "Plan it", text, cut = false }));

    private async Task<BoardCardViewModel> Board(string status = "succeeded", string step = "succeeded", string run = Run, string title = "Plan the export")
    {
        var card = BoardSamples.Card("crd_1", "In Progress", title) with
        {
            LatestRun = new BoardCardRunSummaryView(run, "card-plan", status, Error: null, BoardSamples.Noon, EndedAt: null, Steps: [new BoardCardRunStepView("plan", "Plan it", step)]),
        };
        _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github));
        await _hub.Refresh(_url, Token);
        return _hub.Columns.SelectMany(static c => c.All).Single();
    }

    [Fact]
    public async Task The_open_card_offers_the_message_of_its_ended_step()
    {
        Say("said", "Which export format do you want?");
        var card = await Board();
        Assert.Empty(_server.StepMessageCalls);   // a closed card reads nothing

        _hub.SelectCard(card);

        Assert.True(card.HasLastMessage);
        Assert.Equal(("Plan it", "Which export format do you want?"), (card.LastMessage!.TitleText, card.LastMessage.Text));
        Assert.Equal([Run], _server.StepMessageCalls);
    }

    [Fact]
    public async Task The_card_offers_nothing_until_the_step_has_ended()
    {
        Say("running");
        var card = await Board("running", "running");
        _hub.SelectCard(card);
        Assert.False(card.HasLastMessage);

        Say("said", "Done.");
        _ = await Board();
        Assert.Equal("Done.", card.LastMessage?.Text);

        Say("running");
        _ = await Board("running", "running");
        Assert.False(card.HasLastMessage);
    }

    [Fact]
    public async Task An_ended_steps_message_is_offered_while_a_later_step_of_the_run_works()
    {
        Say("said", "Planned.");
        var card = await Board("running");

        _hub.SelectCard(card);

        Assert.Equal((true, "Plan it", "Planned."), (card.HasLastMessage, card.LastMessage?.TitleText, card.LastMessage?.Text));
    }

    [Theory]
    [InlineData("missing", Labels.StepMessageMissing)]
    [InlineData("unrecorded", Labels.StepMessageUnrecorded)]
    public async Task An_agent_without_a_readable_conversation_gets_a_sentence(string state, string sentence)
    {
        Say(state);
        var card = await Board();

        _hub.SelectCard(card);

        Assert.Equal((true, sentence), (card.HasLastMessage, card.LastMessage?.NoteText));
    }

    [Fact]
    public async Task News_that_does_not_move_the_run_reads_nothing_again()
    {
        Say("said", "Done.");
        _hub.SelectCard(await Board());

        var card = await Board(title: "Plan the export again");

        Assert.Equal("Done.", card.LastMessage?.Text);
        Assert.Equal([Run], _server.StepMessageCalls);
    }

    [Fact]
    public async Task Another_run_never_shows_the_old_ones_message()
    {
        Say("said", "Old.");
        var card = await Board();
        _hub.SelectCard(card);
        Assert.True(card.HasLastMessage);
        _server.StepMessageGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = await Board(run: "card-plan@1:4");

        Assert.False(card.HasLastMessage);
    }

    [Fact]
    public async Task A_card_without_a_run_reads_nothing()
    {
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "To Do", "Plan the export")], [], leftBehind: 0, BoardSamples.Github));
        await _hub.Refresh(_url, Token);

        _hub.SelectCard(_hub.Columns.SelectMany(static c => c.All).Single());

        Assert.Empty(_server.StepMessageCalls);
    }
}

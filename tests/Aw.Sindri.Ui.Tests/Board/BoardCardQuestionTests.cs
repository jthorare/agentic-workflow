using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6351: a card whose run asks a question offers the choices, sends one with its note, and does not offer to advance.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardQuestionTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardCardViewModel> Card(BoardCardView served)
    {
        _server.SeedBoards(BoardSamples.Board([served], [], leftBehind: 0, BoardSamples.Github));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
        await hub.Refresh(_url, Token);
        return hub.Columns.SelectMany(static c => c.All).Single();
    }

    private static CardReplyChoice Choice(BoardCardViewModel card, string value) => card.AnswerChoices.Single(c => string.Equals(c.Value, value, StringComparison.Ordinal));

    [Fact]
    public async Task The_choices_of_the_open_question_are_on_the_card()
    {
        CardQuestionSamples.Serve(_server);

        var card = await Card(CardQuestionSamples.Waiting());

        Assert.True(card.HasAnswerChoices);
        Assert.Equal(["build (recommended)", "revise", "stop"], card.AnswerChoices.Select(static c => c.Label), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_choice_is_shown_clean_and_sent_as_served()
    {
        CardQuestionSamples.Serve(_server, choices: ["ship\u202E it"]);

        var card = await Card(CardQuestionSamples.Waiting());
        var choice = Assert.Single(card.AnswerChoices);
        await card.AnswerAsync(choice, Token);

        Assert.DoesNotContain('\u202E', choice.Label);
        Assert.Equal("ship\u202E it", Assert.Single(_server.AnsweredSteps).Body.Choice);
    }

    [Theory]
    [InlineData("Keep the old column", "Keep the old column")]
    [InlineData("  ", null)]
    [InlineData("", null)]
    public async Task The_note_goes_with_the_answer(string typed, string? sent)
    {
        CardQuestionSamples.Serve(_server);
        var card = await Card(CardQuestionSamples.Waiting());

        card.AnswerNote = typed;
        await card.AnswerAsync(Choice(card, "revise"), Token);

        Assert.Equal((CardQuestionSamples.Run, "ask", new AnswerStepBody(Choice: "revise", Ask: 4, Note: sent)), Assert.Single(_server.AnsweredSteps));
        Assert.False(card.HasAnswerChoices);
        Assert.Empty(_server.StartedWorkflows);   // Sindri starts the re-run itself
        Assert.Empty(_server.RerunWorkflowRuns);
    }

    [Fact]
    public async Task A_second_press_while_the_answer_is_on_its_way_sends_nothing()
    {
        CardQuestionSamples.Serve(_server);
        var card = await Card(CardQuestionSamples.Waiting());
        var held = new TaskCompletionSource();
        _server.AnswerStepGate = held;

        var first = card.AnswerAsync(Choice(card, "build"), Token);
        await card.AnswerAsync(Choice(card, "stop"), Token);
        held.SetResult();
        await first;

        Assert.Equal("build", Assert.Single(_server.AnsweredSteps).Body.Choice);
    }

    [Fact]
    public async Task A_refused_answer_keeps_the_choices_and_the_note_and_says_why()
    {
        CardQuestionSamples.Serve(_server);
        var card = await Card(CardQuestionSamples.Waiting());
        _server.AnswerStepRefusal = new Error("SND-CLI-003", ErrorKind.Invalid, "the note is too long");
        card.AnswerNote = "Keep the old column";

        await card.AnswerAsync(Choice(card, "revise"), Token);

        Assert.Equal((true, "Keep the old column", "the note is too long"), (card.HasAnswerChoices, card.AnswerNote, card.AnswerErrorText));
    }

    [Fact]
    public async Task A_card_with_an_open_question_does_not_offer_to_advance()
    {
        CardQuestionSamples.Serve(_server);

        var card = await Card(CardQuestionSamples.Waiting());

        Assert.Null(card.PrimaryQuickAction);
        Assert.Contains(card.QuickActionMenuItems, static a => a.TargetColumn is not null);   // the menu still moves it
    }
}

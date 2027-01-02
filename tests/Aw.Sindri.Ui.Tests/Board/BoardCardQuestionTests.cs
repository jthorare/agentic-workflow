using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Workflows;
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
    private readonly FakeTimeProvider _clock = new(BoardSamples.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardCardViewModel> Card(BoardCardView served)
    {
        _server.SeedBoards(BoardSamples.Board([served], [], leftBehind: 0, BoardSamples.Github));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: _clock);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Two_open_questions_offer_no_buttons_on_the_card(bool secondTakesText)
    {
        CardQuestionSamples.Serve(_server);
        CardQuestionSamples.Edit(_server, nodes =>
        {
            var second = nodes[0]!.DeepClone();
            second["itemIndex"] = 1;
            if (secondTakesText)
            {
                _ = second["question"]!.AsObject().Remove("choices");
            }

            nodes.Add(second);
        });

        var card = await Card(CardQuestionSamples.Waiting());

        Assert.False(card.HasAnswerChoices);
    }

    [Fact]
    public async Task The_whole_question_and_what_was_seen_replace_the_cut_line_over_the_buttons()
    {
        var question = "The export has two layouts. " + new string('x', 200) + " Drop the old column?";
        CardQuestionSamples.Serve(_server);
        CardQuestionSamples.Edit(_server, nodes => (nodes[0]!["question"]!["question"], nodes[0]!["question"]!["observed"]) = (question, "two reports read it"));

        var card = await Card(CardQuestionSamples.Waiting());

        Assert.Equal((question, "two reports read it"), (card.AnswerQuestionText, card.AnswerObservedText));
        Assert.False(card.HasCardStopReason);   // no cut copy above, and no "answer in its chat"
    }

    [Fact]
    public async Task The_next_question_with_the_same_words_is_read_after_an_answer()
    {
        CardQuestionSamples.Serve(_server);
        var card = await Card(CardQuestionSamples.Waiting());
        CardQuestionSamples.Edit(_server, static nodes => (nodes[0]!["itemIndex"], nodes[0]!["question"]!["ask"]) = (1, 5));

        await card.AnswerAsync(Choice(card, "build"), Token);

        Assert.True(card.HasAnswerChoices);
        Assert.Equal(string.Empty, card.AnswerNote);
    }

    [Fact]
    public async Task A_refusal_because_the_question_was_asked_again_reads_the_new_one_and_keeps_the_note()
    {
        CardQuestionSamples.Serve(_server);
        var card = await Card(CardQuestionSamples.Waiting());
        CardQuestionSamples.Serve(_server, ask: 5);
        _server.AnswerStepRefusal = new Error("SND-GRAPH-031", ErrorKind.Conflict, "the question was asked again");
        card.AnswerNote = "Keep the old column";

        await card.AnswerAsync(Choice(card, "revise"), Token);
        _server.AnswerStepRefusal = null;
        var kept = (card.AnswerNote, card.AnswerErrorText);
        await card.AnswerAsync(Choice(card, "revise"), Token);

        Assert.Equal(("Keep the old column", "the question was asked again"), kept);
        Assert.Equal(5, _server.AnsweredSteps[^1].Body.Ask);
    }

    [Fact]
    public async Task A_failed_read_of_the_run_is_tried_again()
    {
        _server.WorkflowRunAnswers[CardQuestionSamples.Run] = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-GRAPH-008", "busy");
        var card = await Card(CardQuestionSamples.Waiting());
        var offered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        card.PropertyChanged += (_, _) =>
        {
            if (card.HasAnswerChoices)
            {
                _ = offered.TrySetResult();
            }
        };

        CardQuestionSamples.Serve(_server);
        _clock.Advance(BoardHubViewModel.SessionReadEvery);

        await offered.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);   // real time: the fake clock never runs out on its own
    }

    [Fact]
    public async Task The_session_read_offers_the_choices_too()
    {
        CardQuestionSamples.Serve(_server);
        var busy = BoardSamples.Card("crd_1", "In Progress", "Plan the export", sessions: 1);
        _server.SeedBoards(BoardSamples.Board([busy], [], leftBehind: 0, BoardSamples.Github));
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: _clock);
        await hub.Refresh(_url, Token);
        hub.SetShown(shown: true);
        await hub.CatchUp;
        var card = hub.Columns.SelectMany(static c => c.All).Single();
        var offered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        card.PropertyChanged += (_, _) =>
        {
            if (card.HasAnswerChoices)
            {
                _ = offered.TrySetResult();
            }
        };

        _server.SeedBoards(BoardSamples.Board([busy with { LatestRun = CardQuestionSamples.Waiting().LatestRun }], [], leftBehind: 0, BoardSamples.Github));
        _clock.Advance(BoardHubViewModel.SessionReadEvery);

        await offered.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);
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

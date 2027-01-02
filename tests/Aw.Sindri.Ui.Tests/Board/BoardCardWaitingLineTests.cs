using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

[Lane(TestLane.Unit)]
public sealed class BoardCardWaitingLineTests
{
    private static BoardCardPorts Ports => new(static (_, _) => Task.FromResult<Error?>(null), static (_, _) => Task.FromResult(false));

    [Theory]
    [InlineData("waiting", "Ship it?", null, "In Progress", "Waiting on you: Ship it?")]              // a run's question
    [InlineData("waiting", "Ship it?", "claude-code/sess-1", "In Progress", "Waiting on you: Ship it?")] // the question of the run's live agent
    [InlineData("waiting", null, null, "In Progress", "Waiting on your decision.")]                   // a wait with no question text
    [InlineData("waiting", null, "claude-code/sess-1", "In Progress", "Waiting on your decision.")]
    [InlineData("waiting", "Ship it?", "claude-code/sess-1", "Done", "Waiting for you: Ship it?")]    // a done card draws no stop reason, so the status line asks
    [InlineData("waiting", null, "claude-code/sess-1", "Done", "Waiting for you")]
    [InlineData("running", null, "claude-code/sess-1", "In Progress", null)]                          // not waiting
    public void A_card_says_it_waits_exactly_once(string status, string? question, string? session, string column, string? line)
    {
        var card = new BoardCardViewModel(
            BoardSamples.Card("crd_1", column, "Build") with
            {
                LatestRun = new BoardCardRunSummaryView("stage-in-progress-build@1:2", "stage-in-progress-build", status, Error: null, BoardSamples.Noon)
                {
                    LaunchSession = session,
                    WaitingQuestion = question,
                },
            },
            Ports);

        Assert.Equal(line is null ? [] : [line], WaitingLines(card), StringComparer.Ordinal);
    }

    [Fact]
    public void A_session_card_whose_agent_asks_keeps_its_one_line()
    {
        var card = new BoardCardViewModel(
            new BoardSessionOnlyCardView("sess:claude-code/s1", "In Progress", "Active session", IssueKey: null, "claude-code", "asking", ["claude-code/s1"]),
            Ports);

        Assert.Equal(["Waiting for you"], WaitingLines(card), StringComparer.Ordinal);
    }

    [Fact]
    public void A_pull_request_that_waits_for_review_keeps_its_one_line()
    {
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42) with { Review = "waiting" }), Ports);

        Assert.Equal(["Waiting for you"], WaitingLines(card), StringComparer.Ordinal);
    }

    // the two places on the card's face that say in words that it waits
    private static string[] WaitingLines(BoardCardViewModel card) =>
        [.. new[] { card.HasCardStopReason ? card.StopReasonText : string.Empty, card.HasStatusLine ? card.StatusLine : string.Empty }
            .Where(static t => t.StartsWith("Waiting", StringComparison.Ordinal))];
}

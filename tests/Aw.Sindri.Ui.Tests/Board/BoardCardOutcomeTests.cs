using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A run that says it stopped or had nothing to do is not drawn as done, and offers no next column (issue 6358).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardOutcomeTests
{
    private const string Said = "Stopped at Review the plan. Nothing was built.";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<BoardCardViewModel> Drawn(string kind)
    {
        var run = new BoardCardRunSummaryView("build@1:1", "build", "succeeded", CompletedSteps: 3, TotalSteps: 3,
            Steps: [new("plan", "Plan", "succeeded"), new("build", "Build", "skipped"), new("review", "Review", "skipped")])
        {
            Outcome = new RunOutcomeView(kind, Said, "person"),
        };
        var server = new FakeSindriApi();
        server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Rate limit the export") with { LatestRun = run }], [], leftBehind: 0, BoardSamples.Github));
        var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
        await hub.Refresh(_url, Token);
        return Assert.Single(hub.Columns.SelectMany(static c => c.All));
    }

    [Theory]
    [InlineData("stopped", "■ Stopped")]
    [InlineData("nothing", "○ Nothing to do")]
    [InlineData("later", "○ Ended")]
    public async Task A_run_that_did_not_do_the_work_is_not_drawn_as_done(string kind, string label)
    {
        var card = await Drawn(kind);

        Assert.StartsWith(label, card.RunChipLabel, StringComparison.Ordinal);
        Assert.Equal((false, Said, "STEPS · 1/3"), (card.IsRunChipSucceeded, card.OutcomeText, card.RunProgressHeader));
        Assert.NotEqual(BoardCardQuickActionKind.MoveToColumn, card.PrimaryQuickAction?.Kind);
    }

    [Fact]
    public async Task A_run_that_says_done_stays_green_and_offers_the_next_column()
    {
        var card = await Drawn("done");

        Assert.Equal((true, Said), (card.IsRunChipSucceeded, card.OutcomeText));
        Assert.Equal(BoardCardQuickActionKind.MoveToColumn, card.PrimaryQuickAction?.Kind);
    }
}

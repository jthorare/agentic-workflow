using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The board draws the status the server made: the word in the sidebar, the colour and the one line, and it works none of them out itself (seam A).</summary>
public sealed class BoardCardStatusTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(BoardSamples.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static CardStatusView Status(string word, string tone, string line, TimeSpan age = default) => new(word, tone, line, BoardSamples.Noon - age);

    private static BoardCardView Card(string column, CardStatusView status, BoardPrStatusView? pr = null) =>
        BoardSamples.Card("crd_1", column, "Rate limit the export", pr, sessions: 1, working: 0) with { Status = status };

    private async Task<BoardHubViewModel> Shown(BoardCardView card, BoardSourceView? github = null)
    {
        _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, github ?? BoardSamples.Github));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: _clock);
        await hub.Refresh(_url, Token);
        return hub;
    }

    private static BoardCardViewModel Drawn(BoardHubViewModel hub) => Assert.Single(hub.Columns.SelectMany(static c => c.All));

    [Theory]
    [InlineData("Idle", "quiet", "Idle", false, false, false)]
    [InlineData("Running", "active", "Build · step 3 of 6", true, false, false)]
    [InlineData("Needs you", "waiting", "Needs you · step 3 of 6", false, true, false)]
    [InlineData("Stopped", "failed", "Stopped · Build failed", false, false, true)]
    public async Task The_colour_and_the_sidebar_word_are_the_served_ones(string word, string tone, string line, bool active, bool waiting, bool failed)
    {
        var hub = await Shown(Card("In Progress", Status(word, tone, line), BoardSamples.Pr(40, ci: "fail")));

        var card = Drawn(hub);
        Assert.Equal((active, waiting, failed), (card.IsActive, card.IsWaiting, card.IsFailed));
        Assert.Equal((word, line, word), (card.StatusWord, card.CardLine, card.DetailAgentStatus));
        Assert.Equal(word, Assert.Single(hub.SidebarAgents).StatusText);
        Assert.Equal((true, false), (card.HasServedStatus, card.ShowsStatusText));
    }

    [Fact]
    public async Task The_card_is_not_read_out_twice_for_one_run()
    {
        var run = new BoardCardRunSummaryView("build@1:1", "build", "running", Error: null, BoardSamples.Noon);
        var hub = await Shown(Card("In Progress", Status("Running", "active", "Build · step 3 of 6")) with { LatestRun = run });

        var card = Drawn(hub);
        Assert.False(card.ShowsRunChip);
        Assert.DoesNotContain(card.LatestRunText, card.Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_line_of_something_that_runs_counts_its_minutes()
    {
        var hub = await Shown(Card("In Progress", Status("Running", "active", "Build · step 3 of 6", TimeSpan.FromMinutes(12.5))));

        Assert.Equal("Build · step 3 of 6 · 12 min", Drawn(hub).CardLine);
    }

    [Fact]
    public async Task A_line_with_nothing_to_wait_for_counts_nothing()
    {
        var hub = await Shown(Card("Done", Status("Merged", "quiet", "Merged · not shipped yet", TimeSpan.FromHours(3))));

        Assert.Equal("Merged · not shipped yet", Drawn(hub).CardLine);
    }

    [Fact]
    public async Task A_failing_check_is_still_counted_when_the_card_is_not_red()
    {
        var hub = await Shown(Card("In Progress", Status("Idle", "quiet", "Idle"), BoardSamples.Pr(40, ci: "fail")));

        Assert.Equal((false, true, false), (Drawn(hub).IsFailed, Drawn(hub).IsPrBroken, Drawn(hub).IsPrCiOk));
        Assert.Equal((1, 1), (hub.NeedsYouCount, hub.FailingPrCount));
    }

    [Theory]
    [InlineData("SND-INDEX-401", true, "GitHub isn't syncing (SND-INDEX-401). The radar may be out of date.")]
    [InlineData("SND-CONTEXT-059", false, "")]
    public async Task A_sync_that_failed_after_a_good_one_hides_the_radar_unless_it_was_the_time_cap(string code, bool stale, string line)
    {
        var hub = await Shown(Card("In Progress", Status("Idle", "quiet", "Idle")), BoardSamples.Github with { LastCode = code });

        Assert.Equal((stale, line), (hub.ShowsConnect, hub.SourceText));
    }
}

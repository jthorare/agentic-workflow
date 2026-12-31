using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The board draws the status the server made: the word in the sidebar, the colour and the one line, and it works none of them out itself (seam A).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardStatusTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(BoardSamples.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static CardStatusView Status(string word, string tone, string line, TimeSpan age = default) => new(word, tone, line, BoardSamples.Noon - age);

    private static BoardCardView Card(string column, CardStatusView status, BoardPrStatusView? pr = null) =>
        BoardSamples.Card("crd_1", column, "Rate limit the export", pr, sessions: 1, working: 0) with { Status = status };

    private static BoardCardRunSummaryView Run(string status) => new("build@1:1", "build", status, Error: null, BoardSamples.Noon);

    private async Task<BoardHubViewModel> Shown(BoardCardView card, BoardSourceView? github = null, int leftBehind = 0)
    {
        _server.SeedBoards(BoardSamples.Board([card], [], leftBehind, github ?? BoardSamples.Github));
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
    public async Task The_card_the_live_list_and_the_panel_say_the_same_words_while_background_work_runs()
    {
        var hub = await Shown(Card("In Progress", Status("Running", "quiet", "Running · work runs in the background", TimeSpan.FromMinutes(20.5))));

        var card = Drawn(hub);
        const string Said = "Running · work runs in the background · 20 min";
        var row = Assert.Single(hub.SidebarAgents);
        Assert.Equal((Said, Said, Said), (card.CardLine, row.StatusText, card.DetailAgentStatus));
        Assert.Equal((false, false, false), (card.IsActive, card.IsWaiting, row.IsRunning));

        _clock.Advance(TimeSpan.FromMinutes(2));
        hub.TickRunProgress();

        Assert.Equal("Running · work runs in the background · 22 min", Assert.Single(hub.SidebarAgents).StatusText);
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

    [Theory]
    [InlineData("Running", "active", "running")]
    [InlineData("Needs you", "waiting", "waiting")]
    public async Task A_line_of_something_that_runs_counts_its_minutes(string word, string tone, string run)
    {
        var card = Card("In Progress", Status(word, tone, "Build · step 3 of 6", TimeSpan.FromMinutes(12.5))) with { LatestRun = Run(run) };

        Assert.Equal("Build · step 3 of 6 · 12 min", Drawn(await Shown(card)).CardLine);
    }

    [Fact]
    public async Task A_line_with_no_start_shows_no_age()
    {
        var card = Card("In Progress", Status("Running", "active", "Working") with { Since = null }) with { LatestRun = Run("running") };

        Assert.Equal("Working", Drawn(await Shown(card)).CardLine);
    }

    [Fact]
    public async Task A_card_an_agent_works_on_with_no_run_counts_its_minutes_and_is_ticked()
    {
        var hub = await Shown(Card("In Progress", Status("Running", "active", "Working", TimeSpan.FromMinutes(12))));

        Assert.Equal(("Working · 12 min", true), (Drawn(hub).CardLine, hub.NeedsTick));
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

    [Fact]
    public async Task A_sync_that_failed_after_a_good_one_takes_the_radar_away_without_asking_to_connect()
    {
        var card = Card("In Progress", Status("Idle", "quiet", "Idle"), BoardSamples.Pr(40, radar: "conflicts_idle"));
        var hub = await Shown(card, BoardSamples.Github with { LastCode = "SND-INDEX-401" }, leftBehind: 1);

        Assert.Equal(
            (false, "GitHub isn't syncing (SND-INDEX-401). The radar may be out of date.", false),
            (hub.ShowsConnect, hub.SourceText, hub.ShowsRadarPill));
        Assert.Equal((false, 0, 0, 0), (Drawn(hub).IsLeftBehind, hub.LeftBehind, hub.NeedsYouCount, hub.Buckets.Count));
    }

    [Fact]
    public async Task A_sync_that_hit_its_time_cap_keeps_the_radar()
    {
        var card = Card("In Progress", Status("Idle", "quiet", "Idle"), BoardSamples.Pr(40, radar: "conflicts_idle"));
        var hub = await Shown(card, BoardSamples.Github with { LastCode = "SND-CONTEXT-059" }, leftBehind: 1);

        Assert.Equal((false, string.Empty, true), (hub.ShowsConnect, hub.SourceText, hub.ShowsRadarPill));
        Assert.Equal((true, 1, 1), (Drawn(hub).IsLeftBehind, hub.LeftBehind, hub.NeedsYouCount));
    }

    [Fact]
    public async Task The_radar_filter_waits_out_a_failed_sync_and_comes_back()
    {
        var card = Card("In Progress", Status("Idle", "quiet", "Idle"));
        var hub = await Shown(card);
        hub.ToggleRadar();
        Assert.Empty(hub.Columns.SelectMany(static c => c.Cards));

        _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github with { LastCode = "SND-INDEX-401" }));
        await hub.Refresh(_url, Token);
        Assert.Equal((true, 1), (hub.IsRadarOn, hub.Columns.Sum(static c => c.Cards.Count)));

        _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        Assert.Equal((true, 0), (hub.IsRadarOn, hub.Columns.Sum(static c => c.Cards.Count)));
    }

    [Fact]
    public async Task A_card_being_started_is_blue_whatever_the_server_said_last()
    {
        var started = new TaskCompletionSource<Error?>();
        var card = new BoardCardViewModel(
            Card("To Do", Status("Stopped", "failed", "Stopped · Build failed")) with { Sessions = [], LatestRun = Run("failed") },
            new BoardCardPorts(static (_, _) => Task.FromResult<Error?>(result: null), new FakeLauncher().OpenUri, Clock: _clock) { StartCard = (_, _, _) => started.Task });

        var start = card.Start(Token);
        var during = (card.StatusWord, card.CardLine, card.IsActive, card.IsFailed, card.IsLineQuiet);
        var (chip, name) = (card.ShowsRunChip, card.Name);
        started.SetResult(result: null);
        await start;

        Assert.Equal(("Starting", "Starting agent…", true, false, false), during);
        Assert.Equal(("Stopped", true), (card.StatusWord, card.IsFailed));
        Assert.False(chip);
        Assert.StartsWith("Rate limit the export, Starting agent…", name, StringComparison.Ordinal);
        Assert.StartsWith("Rate limit the export, Stopped · Build failed", card.Name, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Idle", "quiet", "failed", true)]
    [InlineData("Stopped", "failed", "failed", false)]
    [InlineData("Hands-off", "quiet", "running", true)]
    [InlineData("Running", "active", "running", false)]
    public async Task The_run_chip_shows_what_the_line_leaves_out(string word, string tone, string run, bool shown)
    {
        var hub = await Shown(Card("In Progress", Status(word, tone, word)) with { LatestRun = Run(run) });

        Assert.Equal(shown, Drawn(hub).ShowsRunChip);
    }

    [Theory]
    [InlineData("Running", "Build · step 3 of 6", "Running, Build · step 3 of 6")]
    [InlineData("Idle", "Idle", "Idle")]
    public async Task The_card_is_read_out_with_its_word(string word, string line, string spoken)
    {
        var hub = await Shown(Card("In Progress", Status(word, "active", line)));

        Assert.StartsWith("Rate limit the export, " + spoken, Drawn(hub).Name, StringComparison.Ordinal);
        Assert.DoesNotContain(word + ", " + word, Drawn(hub).Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tick_repaints_the_line_only_when_its_minutes_change()
    {
        var hub = await Shown(Card("In Progress", Status("Running", "active", "Build · step 3 of 6", TimeSpan.FromMinutes(2))) with { LatestRun = Run("running") });
        var card = Drawn(hub);
        hub.TickRunProgress();
        var raised = new List<string?>();
        card.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        hub.TickRunProgress();
        Assert.DoesNotContain(nameof(card.CardLine), raised, StringComparer.Ordinal);

        _clock.Advance(TimeSpan.FromMinutes(1));
        hub.TickRunProgress();
        _ = Assert.Single(raised, static n => string.Equals(n, nameof(BoardCardViewModel.CardLine), StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_tick_moves_the_minutes_of_a_line_with_no_run()
    {
        var hub = await Shown(Card("In Progress", Status("Running", "active", "Working", TimeSpan.FromMinutes(2))));
        var card = Drawn(hub);
        var raised = new List<string?>();
        card.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _clock.Advance(TimeSpan.FromMinutes(1));
        hub.TickRunProgress();

        Assert.Equal([nameof(card.CardLine)], raised, StringComparer.Ordinal);
        Assert.Equal("Working · 3 min", card.CardLine);
    }

    [Fact]
    public async Task A_tick_moves_the_panels_words_too_while_background_work_runs()
    {
        var hub = await Shown(Card("In Progress", Status("Running", "quiet", "Running · work runs in the background", TimeSpan.FromMinutes(2))));
        var card = Drawn(hub);
        var raised = new List<string?>();
        card.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _clock.Advance(TimeSpan.FromMinutes(1));
        hub.TickRunProgress();

        Assert.Equal([nameof(card.CardLine), nameof(card.DetailAgentStatus)], raised, StringComparer.Ordinal);
        Assert.Equal("Running · work runs in the background · 3 min", card.DetailAgentStatus);
    }

    [Fact]
    public async Task A_tick_leaves_a_line_with_no_start_alone()
    {
        var hub = await Shown(Card("In Progress", Status("Running", "active", "Working") with { Since = null }));
        var raised = new List<string?>();
        Drawn(hub).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _clock.Advance(TimeSpan.FromMinutes(1));
        hub.TickRunProgress();

        Assert.Equal((false, 0), (hub.NeedsTick, raised.Count));
    }
}

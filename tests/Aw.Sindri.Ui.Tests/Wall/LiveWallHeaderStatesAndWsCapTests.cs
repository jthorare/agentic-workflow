using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Services;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Wall;
using Aw.Sindri.Ui.Views.Work;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Wall;

/// <summary>
/// Live Wall header sanitization, 340 px @ 1.3x non-collapsible alert chip, pane states (TakenOver/Gone/Reconnecting/filter-empty/0-Rex),
/// partial-sync `SND-BOARD-006`, and 12-stream WebSocket cap (boards spec PR 12, TP-33).
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class LiveWallHeaderStatesAndWsCapTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly FakeSindriApi _server = new();
    private readonly InMemoryPreferencesStore _store = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SessionRowView Session(string provider, string id, string title, string? pane = "%1", string? rexBlock = null, string state = "running") =>
        new(
            $"{provider}/{id}",
            provider,
            provider,
            id,
            IdKnown: true,
            state,
            Asking: null,
            StateSource: "hook",
            Estimated: false,
            Repo: "agentic-workflow",
            Worktree: null,
            new SessionHostView(
                pane is not null ? "tmux" : "rex",
                pane is not null ? "tmux" : "Rex",
                pane is not null ? "sindri" : null,
                1,
                Terminal: null,
                pane is not null ? id : null,
                pane,
                Socket: null,
                rexBlock),
            Lane: null,
            LaunchId: null,
            StartedAt: A.Noon,
            Since: A.Noon,
            new SessionFocusView("none", Possible: false, Why: null),
            Title: title,
            Pid: 2000);

    [Fact]
    public async Task A_retry_asks_the_server_when_the_pane_row_has_lost_its_tmux_pane()
    {
        var connector = new FakeTerminalConnector { Script = [], EndsWith = 4017 };
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), connector, () => "brd_1", isMac: true);
        wall.SetShown(shown: true);
        var row = Session("claude-code", "s1", "Pane 1");
        wall.SyncSessions([row], _url);
        var pane = Assert.Single(wall.Panes);
        for (var i = 0; i < 200 && pane.Terminal.State != TerminalState.CantTell; i++)
        {
            await Task.Delay(10, Token);
        }

        wall.SyncSessions([row with { Host = row.Host with { Pane = null } }], _url);
        var before = connector.Connected.Count;
        pane.Terminal.RetryNow();

        Assert.Equal(before + 1, connector.Connected.Count);
    }

    [Fact]
    public void Sanitizer_strips_ANSI_escapes_and_Unicode_bidi_controls()
    {
        var raw = "\x1B[31mENG-42\x1B[0m \u202Espoof\u202C \u2066isolate\u2069 \x1B]0;evil\x07title";
        var cleaned = WallSanitizer.Clean(raw);

        Assert.Equal("ENG-42 spoof isolate title", cleaned);
        Assert.DoesNotContain("\x1B", cleaned, StringComparison.Ordinal);
        Assert.DoesNotContain("\u202E", cleaned, StringComparison.Ordinal);
        Assert.DoesNotContain("\u2066", cleaned, StringComparison.Ordinal);
    }

    [Fact]
    public Task Header_keeps_slot_state_dot_and_Extra_usage_chip_visible_at_340px_1_3x_with_Group_landmark() =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LiveWallHeaderStatesAndWsCapTests).Assembly).Dispatch(() =>
        {
            using var cardVm = MakeAlertCard();
            var card = new WallPaneCard { DataContext = cardVm, Width = 340, Height = 300 };
            var window = new Window { Content = card, Width = 360, Height = 340, FontSize = 14 * 1.3 };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                AssertHeaderGeometry(card, cardVm);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return Task.FromResult(true);
        }, Token);

    [Fact]
    public void Wall_caps_live_WebSockets_at_12_and_disables_Sync_to_Rex_when_zero_Rex_or_tmux_panes()
    {
        var connector = new CountingTerminalConnector();
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), connector, () => "brd_1", isMac: true);
        wall.SetShown(shown: true);

        wall.SyncSessions([Session("cursor", "nopane", "Plain editor", pane: null, rexBlock: null)], _url);
        Assert.False(wall.CanSyncToRex);

        var many = Enumerable.Range(1, 15)
            .Select(i => Session(
                i % 2 == 0 ? "antigravity" : "claude-code",
                string.Create(CultureInfo.InvariantCulture, $"s{i}"),
                string.Create(CultureInfo.InvariantCulture, $"Pane {i}"),
                pane: i <= 8 ? string.Create(CultureInfo.InvariantCulture, $"%{i}") : null,
                rexBlock: string.Create(CultureInfo.InvariantCulture, $"blk-{i}")))
            .ToList();
        wall.SyncSessions(many, _url);

        Assert.True(wall.CanSyncToRex);
        Assert.Equal(12, LiveWallViewModel.MaxLiveStreams);
        Assert.Equal(12, wall.Panes.Count(static p => p.IsConnected));
        Assert.Equal(12, connector.Opens);
    }

    [Fact]
    public async Task Wall_covers_filter_empty_Clear_TakenOver_Gone_Reconnecting_and_partial_sync_notice()
    {
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), connector: null, () => "brd_1", isMac: true);
        wall.SyncSessions([Session("claude-code", "s1", "Pane 1", pane: "%1", rexBlock: "blk-1")], _url);

        wall.FilterText = "zzz-no-match";
        Assert.True(wall.ShowsFilterEmpty);
        wall.ClearFilters();
        Assert.False(wall.ShowsFilterEmpty);
        _ = Assert.Single(wall.VisiblePanes);

        var first = wall.Panes[0];
        first.Terminal.SocketClosed(4001);
        Assert.Equal((true, "Taken over"), (first.IsTakenOver, first.StateLabel));

        first.Terminal.SocketClosed(4016);
        Assert.Equal((true, "Ended"), (first.IsGone, first.StateLabel));

        first.Terminal.SocketDropped();
        Assert.Equal((true, "Reconnecting"), (first.IsReconnecting, first.StateLabel));

        _server.SyncWallResult = new SyncRexWallResult("brd_1", "brd_1-wall", ["claude-code/s1"], ["blk-9"], [], "SND-BOARD-006", "External non-tmux Rex block(s) kept separate");
        Assert.True(await wall.SyncToRex(rebuild: false, Token));
        Assert.Contains("SND-BOARD-006", wall.SyncNotice, StringComparison.Ordinal);
    }

    private static WallPaneCardViewModel MakeAlertCard() =>
        new(
            Session("claude-code", "s1", "\x1B[31m\u202EVery long issue title that must truncate cleanly before the alert pill collapses", rexBlock: "blk-1"),
            slotNumber: 1,
            new FakeTimeProvider(A.Noon),
            isMac: true,
            connector: null,
            (_, _) => Task.FromResult<string?>(null))
        {
            QuotaAlertText = "\u25B2 Extra-usage",
        };

    private static void AssertHeaderGeometry(WallPaneCard card, WallPaneCardViewModel cardVm)
    {
        var outer = card.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "PaneCardBorder", StringComparison.Ordinal));
        var header = card.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "PaneHeader", StringComparison.Ordinal));
        var slot = card.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "SlotBadge", StringComparison.Ordinal));
        var dot = card.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "StateDot", StringComparison.Ordinal));
        var alert = card.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "QuotaAlertChip", StringComparison.Ordinal));

        Assert.Equal(AutomationControlType.Group, AutomationProperties.GetControlTypeOverride(outer));
        Assert.True(header.Bounds.Height >= 32, string.Create(CultureInfo.InvariantCulture, $"Header height was {header.Bounds.Height}"));
        Assert.True(slot.IsEffectivelyVisible && slot.Bounds.Width > 0);
        Assert.True(dot.IsEffectivelyVisible && dot.Bounds.Width >= 8);
        Assert.NotNull(dot.Background);
        Assert.True(alert.IsEffectivelyVisible && alert.Bounds.Width > 20, string.Create(CultureInfo.InvariantCulture, $"Alert chip collapsed: width={alert.Bounds.Width}"));
        Assert.NotNull(alert.Background);
        Assert.NotNull(alert.BorderBrush);
        Assert.DoesNotContain("\u202E", cardVm.Title, StringComparison.Ordinal);
        Assert.DoesNotContain("\x1B", cardVm.Title, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_press_on_a_wall_pane_while_rex_opens_asks_once()
    {
        var answer = new TaskCompletionSource<string?>();
        var asked = 0;
        var pane = new WallPaneCardViewModel(
            Session("claude-code", "s1", "one", pane: null, rexBlock: "block:1"),
            1,
            new FakeTimeProvider(A.Noon),
            isMac: true,
            connector: null,
            (_, _) =>
            {
                asked++;
                return answer.Task;
            });

        var first = pane.OpenInRex(Token);
        Assert.Equal("Opening Rex...", pane.RexNote);
        var second = pane.OpenInRex(Token);
        answer.SetResult(null);

        Assert.True(await first);
        Assert.False(await second);
        Assert.Equal(1, asked);
        Assert.Empty(pane.RexNote);
    }

    private sealed class CountingTerminalConnector : ITerminalConnector
    {
        internal int Opens { get; private set; }

        public Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken)
        {
            Opens++;
            return Task.FromResult<ITerminalLink?>(new IdleLink());
        }

        private sealed class IdleLink : ITerminalLink
        {
            public int? CloseCode => null;

            public Task<bool> Send(string json, CancellationToken cancellationToken) => Task.FromResult(true);

            public async IAsyncEnumerable<TerminalServerMessage> Read([EnumeratorCancellation] CancellationToken cancellationToken)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                yield break;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}

using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Mate;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Mate;

/// <summary>The Centralized Mate's drawer (Boards PR 8): Cmd+Shift+M toggles it, opening reads the Mate and offers Start, Start asks for a restart, and closing leaves the Mate running.</summary>
[Lane(TestLane.Unit)]
public sealed class MateDrawerTests : IDisposable
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly InlineUiContext _ui = new();
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.Parse("2026-12-19T12:00:00Z", CultureInfo.InvariantCulture));

    public void Dispose() => _ui.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private MateDrawerViewModel Drawer(Uri? url = null) => new(_server, () => url ?? _url, connector: null);

    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task Opening_reads_the_mate_and_a_stopped_mate_shows_the_status_card_with_Start()
    {
        var drawer = Drawer();

        drawer.Open();
        await Eventually(() => !drawer.IsBusy && drawer.StatusText.Length > 0);

        Assert.True(drawer.IsOpen);
        Assert.True(drawer.ShowStatus);
        Assert.False(drawer.IsRunning);
        Assert.Equal("Start the Mate", drawer.StartLabel);
        Assert.Equal(["mate"], _server.MateCalls);
    }

    [Fact]
    public async Task Start_asks_for_a_restart_and_the_terminal_shows_once_the_mate_runs()
    {
        var drawer = Drawer();
        drawer.Open();
        await Eventually(() => !drawer.IsBusy && drawer.StatusText.Length > 0);

        await drawer.Start();

        Assert.True(drawer.IsRunning);
        Assert.False(drawer.ShowStatus);
        Assert.Equal("Restart", drawer.StartLabel);
        Assert.Equal(["mate", "mate restart"], _server.MateCalls);
    }

    [Fact]
    public async Task A_dropped_terminal_asks_for_a_new_socket_and_gets_one()
    {
        var socket = new FakeTerminalConnector { Script = [], EndsWith = 4017 };
        var drawer = new MateDrawerViewModel(_server, static () => _url, socket);
        drawer.Open();
        await Eventually(() => !drawer.IsBusy && drawer.StatusText.Length > 0);
        await drawer.Start();
        await Eventually(() => drawer.Terminal.State == TerminalState.CantTell);

        drawer.Terminal.RetryNow();

        await Eventually(() => socket.Connected.Count == 2);
    }

    [Fact]
    public async Task A_retry_that_comes_due_after_the_mate_stopped_opens_no_socket()
    {
        var socket = new FakeTerminalConnector { Script = [], EndsWith = 4017 };
        var drawer = new MateDrawerViewModel(_server, static () => _url, socket);
        drawer.Open();
        await Eventually(() => !drawer.IsBusy && drawer.StatusText.Length > 0);
        await drawer.Start();
        await Eventually(() => drawer.Terminal.State == TerminalState.CantTell);
        _server.MateStatus = new MateStatusView("stopped", "snd-mate", ForwarderPort: null, "sindri-launch", Attach: null);
        drawer.Close();
        drawer.Open();
        await Eventually(() => !drawer.IsBusy && !drawer.IsRunning);

        drawer.Terminal.RetryNow();

        _ = Assert.Single(socket.Connected);   // nothing shows the terminal of a Mate that is not running
    }

    [Fact]
    public async Task A_refused_start_shows_the_refusal_and_the_mate_stays_stopped()
    {
        _server.RestartMateError = new Error("SND-MATE-002", ErrorKind.Unavailable, "The Centralized Mate could not be started");
        var drawer = Drawer();
        drawer.Open();
        await Eventually(() => !drawer.IsBusy && drawer.StatusText.Length > 0);

        await drawer.Start();

        Assert.False(drawer.IsRunning);
        Assert.Contains("SND-MATE-002", drawer.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Closing_leaves_the_mate_alone_and_a_late_answer_does_not_reopen_anything()
    {
        var drawer = Drawer();
        drawer.Open();
        drawer.Close();
        await Task.Delay(50, Token);

        Assert.False(drawer.IsOpen);
        Assert.DoesNotContain("mate restart", _server.MateCalls, StringComparer.Ordinal);
        Assert.False(drawer.IsRunning);
    }

    [Fact]
    public async Task Closing_while_a_start_is_in_flight_does_not_cancel_the_restart()
    {
        var gate = new TaskCompletionSource();
        _server.HoldBoardCall("mate restart", gate.Task);
        var drawer = Drawer();
        drawer.Open();
        await Eventually(() => !drawer.IsBusy && drawer.StatusText.Length > 0);

        var start = drawer.Start();
        drawer.Close();

        Assert.False(_server.LastRestartMateToken.IsCancellationRequested);
        gate.SetResult();
        await start;
        Assert.Equal("running", _server.MateStatus.State);
        Assert.False(drawer.IsOpen);
    }

    [Fact]
    public async Task Start_with_no_control_plane_says_so_instead_of_doing_nothing()
    {
        var drawer = new MateDrawerViewModel(_server, () => null, connector: null);

        await drawer.Start();

        Assert.Contains("Start Sindri first", drawer.StatusText, StringComparison.Ordinal);
        Assert.Empty(_server.MateCalls);
    }

    [Fact]
    public async Task A_session_left_from_a_past_control_plane_offers_Restart_not_the_terminal()
    {
        _server.MateStatus = new MateStatusView("stale", "snd-mate", ForwarderPort: null, "sindri-launch", Attach: "tmux attach");
        var drawer = Drawer();

        drawer.Open();
        await Eventually(() => !drawer.IsBusy && drawer.StatusText.Length > 0);

        Assert.False(drawer.IsRunning);
        Assert.True(drawer.ShowStatus);
        Assert.Equal("Restart", drawer.StartLabel);
        Assert.Contains("restarted", drawer.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_running_mate_that_began_a_new_conversation_says_why_and_a_resumed_one_says_nothing()
    {
        const string why = "This is a new conversation: the last one could not be resumed, its agent ended at once.";
        _server.MateStatus = new MateStatusView("running", "snd-mate", 4242, "sindri-launch", "tmux attach", Note: why);
        var drawer = Drawer();

        drawer.Open();
        await Eventually(() => drawer.IsRunning);
        var said = drawer.Note;
        _server.MateStatus = new MateStatusView("running", "snd-mate", 4242, "sindri-launch", "tmux attach");
        await drawer.Start();

        Assert.Equal(why, said);
        Assert.Equal(string.Empty, drawer.Note);
    }

    [Fact]
    public async Task Keys_reach_the_running_mates_socket_and_the_fitted_size_is_what_the_next_attach_opens_at()
    {
        _server.MateStatus = new MateStatusView("running", "snd-mate", 4242, "sindri-launch", "tmux attach");
        var connector = new FakeTerminalConnector { StaysOpen = true };
        var drawer = new MateDrawerViewModel(_server, () => _url, connector);
        var before = await drawer.SendKey("a", "a");

        drawer.Open();
        await Eventually(() => connector.Opens.Count == 1);
        var typed = await drawer.SendKey("a", "a");
        await drawer.Fit(90, 30);
        await drawer.Start();
        await Eventually(() => connector.Opens.Count == 2);

        Assert.Equal(TerminalKeyFate.Dropped, before);
        Assert.NotEqual(TerminalKeyFate.Dropped, typed);
        Assert.Equal((90, 30), (connector.Opens[1].Cols, connector.Opens[1].Rows));
        drawer.Close();
    }

    [Fact]
    public async Task Toggle_opens_and_closes_and_a_drawer_over_a_stopped_sindri_says_so()
    {
        var records = new InMemoryEndpointRecords();
        var stopped = new ShellViewModel(records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await stopped.Restore(Token);
        _ = stopped.Run(Token);
        await Eventually(() => stopped.State == ShellState.NotRunning);
        records.Write(A.Record());
        var running = new ShellViewModel(records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await running.Restore(Token);
        _ = running.Run(Token);
        await Eventually(() => running.State == ShellState.Normal);

        Assert.True(stopped.PressMate());
        Assert.True(stopped.Mate.IsOpen);
        Assert.Equal("Sindri is not running.", stopped.Mate.StatusText);
        Assert.True(running.PressMate());
        Assert.True(running.Mate.IsOpen);
        Assert.True(running.PressMate());
        Assert.False(running.Mate.IsOpen);
    }

    [Fact]
    public async Task Running_rex_mate_enables_open_in_rex_and_focuses_its_block()
    {
        _server.MateStatus = new MateStatusView("running", "snd-mate", 4242, "rex", "rex focus", "block:01a2951f-49fe-79e7-84b0-b9300f3a87e0");
        var drawer = Drawer();

        drawer.Open();
        await Eventually(() => drawer.IsRunning);

        Assert.True(drawer.CanOpenInRex);
        await drawer.OpenInRex();
        Assert.Contains("focus block:01a2951f-49fe-79e7-84b0-b9300f3a87e0", _server.BoardCallLog, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refused_open_in_rex_says_why_on_the_mate_drawer()
    {
        _server.MateStatus = new MateStatusView("running", "snd-mate", 4242, "rex", "rex focus", "block:01a2951f-49fe-79e7-84b0-b9300f3a87e0");
        _server.FocusRexError = new Error("SND-BOARD-005", ErrorKind.Unavailable, "turn on Remote Control");
        var drawer = Drawer();

        drawer.Open();
        await Eventually(() => drawer.IsRunning);
        await drawer.OpenInRex();

        Assert.Contains("Remote Control", drawer.RexNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_press_while_rex_opens_asks_once_and_the_first_says_it_is_opening()
    {
        _server.MateStatus = new MateStatusView("running", "snd-mate", 4242, "rex", "rex focus", "block:01a2951f-49fe-79e7-84b0-b9300f3a87e0");
        var drawer = Drawer();
        drawer.Open();
        await Eventually(() => drawer.IsRunning);
        var answer = new TaskCompletionSource();
        _server.HoldBoardCall("focus block:01a2951f-49fe-79e7-84b0-b9300f3a87e0", answer.Task);

        var first = drawer.OpenInRex();
        Assert.Equal("Opening Rex...", drawer.RexNote);
        var second = drawer.OpenInRex();
        answer.SetResult();
        await Task.WhenAll(first, second);

        _ = Assert.Single(_server.BoardCallLog, static call => call.StartsWith("focus ", StringComparison.Ordinal));
        Assert.Empty(drawer.RexNote);
    }
}

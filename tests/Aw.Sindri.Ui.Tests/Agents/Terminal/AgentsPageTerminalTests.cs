using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>The Agents page hosts the terminal view (agents spec §15.3, U7a): Enter opens it with focus in the list, Esc or Close closes it, j/k and a click switch it.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsPageTerminalTests
{
    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Enter_opens_the_terminal_view_with_focus_in_the_list_and_not_the_sheet()
    {
        var page = await _f.Shown(Token);
        var sheets = new List<SessionOpenRequestedEventArgs>();
        page.OpenRequested += (_, e) => sheets.Add(e);
        _ = page.Press("J");

        var used = page.Press("Enter");

        Assert.True(used);
        Assert.True(page.IsTerminalOpen);
        Assert.Equal(page.SelectedKey, page.TerminalKey);
        Assert.Equal((page.SelectedKey, TerminalSide.List), (page.Terminal.Target?.Key, page.Terminal.Side));
        Assert.Empty(sheets);
    }

    [Fact]
    public async Task Esc_with_focus_in_the_list_closes_the_view_and_keeps_the_cursor_on_the_row()
    {
        var page = await _f.Shown(Token);
        _ = page.Press("J");
        var key = page.SelectedKey;
        _ = page.Press("Enter");

        var used = page.Press("Esc");

        Assert.True(used);
        Assert.False(page.IsTerminalOpen);
        Assert.Null(page.TerminalKey);
        Assert.Equal(key, page.SelectedKey);
    }

    [Fact]
    public async Task The_header_Close_button_closes_the_view()
    {
        var page = await _f.Shown(Token);
        _ = page.Press("J");
        _ = page.Press("Enter");

        page.Terminal.Close();

        Assert.False(page.IsTerminalOpen);
    }

    [Fact]
    public async Task Esc_does_nothing_when_the_view_is_closed()
    {
        var page = await _f.Shown(Token);
        _ = page.Press("J");

        Assert.False(page.Press("Esc"));
    }

    [Fact]
    public async Task J_while_open_switches_the_pane_and_focus_stays_in_the_list()
    {
        var page = await _f.Shown(Token);
        _ = page.Press("J");
        _ = page.Press("Enter");

        _ = page.Press("J");

        Assert.Equal(page.SelectedKey, page.TerminalKey);
        Assert.Equal((page.SelectedKey, TerminalSide.List), (page.Terminal.Target?.Key, page.Terminal.Side));
    }

    [Fact]
    public async Task A_click_on_another_row_while_open_switches_the_pane()
    {
        var page = await _f.Shown(Token);
        var refs = page.Groups.SelectMany(g => g.Rows).Select(r => r.Ref).ToList();
        _ = page.Press("J");
        _ = page.Press("Enter");

        _ = page.Select(refs[^1]);

        Assert.Equal(refs[^1], page.Terminal.Target?.Key);
    }

    [Fact]
    public async Task Selecting_a_row_while_closed_opens_nothing()
    {
        var page = await _f.Shown(Token);
        var refs = page.Groups.SelectMany(g => g.Rows).Select(r => r.Ref).ToList();

        _ = page.Select(refs[0]);

        Assert.False(page.IsTerminalOpen);
    }

    [Fact]
    public async Task Transcript_opens_the_sheet_on_the_row_the_pane_shows()
    {
        var page = await _f.Shown(Token);
        SessionOpenRequestedEventArgs? opened = null;
        page.OpenRequested += (_, e) => opened = e;
        _ = page.Press("J");
        _ = page.Press("Enter");

        page.OpenTranscript();

        Assert.Equal(new DeepLink(DeepLinkKind.Session, page.TerminalKey), opened?.Link);
    }

    [Fact]
    public async Task Opening_by_key_puts_focus_in_the_pane_for_a_row_that_is_drawn_and_refuses_one_that_is_not()
    {
        var page = await _f.Shown(Token);
        var key = page.Groups.SelectMany(g => g.Rows).First(r => r.Row.Host.Pane is { Length: > 0 }).Ref;

        var opened = page.OpenTerminalByKey(key);
        var ghost = page.OpenTerminalByKey("sindri-nothere");

        Assert.True(opened);
        Assert.False(ghost);
        Assert.Equal((key, TerminalSide.Pane, key), (page.TerminalKey, page.Terminal.Side, page.SelectedKey));
    }

    private const string Ready = "{\"t\":\"ready\",\"v\":1,\"host\":{\"socket\":\"s\",\"session\":\"x\",\"pane\":\"%0\"}}";

    // A page with a pane open on a row that has one, its socket the in-memory connector. The socket closes after its script unless staysOpen: a paste that must go out needs a live socket.
    private async Task<(AgentsPageViewModel Page, FakeTerminalConnector Socket)> WithOpenPane(bool staysOpen = false)
    {
        var socket = new FakeTerminalConnector { Script = [Ready], StaysOpen = staysOpen };
        var page = new AgentsPageViewModel(_f.Server, _f.Clipboard, _f.Clock, _f.Catalog, connector: socket);
        page.SetShown(shown: true);
        await page.Refresh(AgentsPageFixture.Url, Token);
        var key = page.Groups.SelectMany(g => g.Rows).First(r => r.Row.Host.Pane is { Length: > 0 }).Ref;
        Assert.True(page.OpenTerminalByKey(key));
        return (page, socket);
    }

    [Fact]
    public async Task A_300_KiB_paste_through_the_page_reaches_no_socket_and_the_pane_says_it_was_too_big()
    {
        var (page, socket) = await WithOpenPane();

        var fate = await page.SendPanePaste(new string('a', 300 * 1024));
        for (var i = 0; i < 200 && page.Terminal.State != TerminalState.Reconnecting; i++)   // the script ended and the socket closed: the pump is done
        {
            await Task.Delay(10, Token);
        }

        Assert.Equal((TerminalKeyFate.TooBig, TerminalState.Reconnecting, 0, "Paste too big to send"), (fate, page.Terminal.State, socket.Sent.Count, page.Terminal.ControlLine));
    }

    [Fact]
    public async Task A_short_paste_through_the_page_goes_out_as_one_paste_message_and_leaves_the_line_empty()
    {
        var (page, socket) = await WithOpenPane(staysOpen: true);

        _ = await page.SendPanePaste("echo hi");
        for (var i = 0; i < 200 && socket.Sent.Count == 0; i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.Equal([TerminalSocketMessages.Paste("echo hi")], socket.Sent);
        Assert.Equal(string.Empty, page.Terminal.ControlLine);
    }

    [Fact]
    public async Task A_short_paste_after_a_too_big_one_clears_the_notice()
    {
        var (page, socket) = await WithOpenPane(staysOpen: true);
        _ = await page.SendPanePaste(new string('a', 300 * 1024));
        var notice = page.Terminal.ControlLine;

        _ = await page.SendPanePaste("echo hi");
        for (var i = 0; i < 200 && socket.Sent.Count == 0; i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.Equal(("Paste too big to send", string.Empty, 1), (notice, page.Terminal.ControlLine, socket.Sent.Count));
    }

    // #5449: a paste tagged with a previous target key is dropped silently instead of landing in the newly shown session.
    [Fact]
    public async Task A_paste_tagged_with_a_different_session_key_is_dropped_without_touching_the_socket()
    {
        var (page, socket) = await WithOpenPane(staysOpen: true);

        var dropped = await page.SendPanePaste("echo wrong", targetKey: "claude-code/other");
        var sent = await page.SendPanePaste("echo right", targetKey: page.TerminalKey);
        for (var i = 0; i < 200 && socket.Sent.Count == 0; i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.Equal(TerminalKeyFate.Dropped, dropped);
        Assert.True(sent is TerminalKeyFate.Sent or TerminalKeyFate.Queued);
        Assert.Equal([TerminalSocketMessages.Paste("echo right")], socket.Sent);
    }

    // A page whose pane fitted before any row opened, then opens a row on the in-memory connector and waits for ready's size message (or just the connect when it sends none).
    private async Task<FakeTerminalConnector> OpenAfterFit(int cols, int rows, bool sends = true)
    {
        var socket = new FakeTerminalConnector { Script = [Ready], StaysOpen = true };
        var page = new AgentsPageViewModel(_f.Server, _f.Clipboard, _f.Clock, _f.Catalog, connector: socket);
        page.SetShown(shown: true);
        await page.Refresh(AgentsPageFixture.Url, Token);
        _ = await page.FitPane(cols, rows);
        var key = page.Groups.SelectMany(g => g.Rows).First(r => r.Row.Host.Pane is { Length: > 0 }).Ref;
        Assert.True(page.OpenTerminalByKey(key));
        for (var i = 0; i < 200 && (sends ? socket.Sent.Count : socket.Opens.Count) == 0; i++)
        {
            await Task.Delay(10, Token);
        }

        return socket;
    }

    [Fact]
    public async Task Leaving_the_page_closes_the_terminals_socket_and_coming_back_opens_it_with_the_fit_again()
    {
        var (page, socket) = await WithOpenPane(staysOpen: true);
        _ = await page.FitPane(100, 50);
        await Until(() => socket.Sent.Count == 1);

        page.SetShown(shown: false);
        await Until(() => socket.Live == 0);

        Assert.Equal((0, 1, true), (socket.Live, socket.Connected.Count, page.IsTerminalOpen));
        Assert.Equal(TerminalState.Connecting, page.Terminal.State);
        page.SetShown(shown: true);
        await Until(() => socket.Sent.Count == 2);
        Assert.Equal((1, 2), (socket.Live, socket.Connected.Count));
        Assert.Equal([TerminalSocketMessages.Size(100, 50), TerminalSocketMessages.Size(100, 50)], socket.Sent);
    }

    [Fact]
    public async Task A_page_that_was_left_asks_for_no_terminal_until_it_is_shown()
    {
        var (page, socket) = await WithOpenPane(staysOpen: true);
        page.SetShown(shown: false);

        page.Terminal.RetryNow();
        var other = page.Groups.SelectMany(g => g.Rows).Last(r => r.Row.Host.Pane is { Length: > 0 }).Ref;
        Assert.True(page.OpenTerminalByKey(other));

        _ = Assert.Single(socket.Connected);
    }

    [Fact]
    public async Task An_ended_terminal_stays_ended_and_is_not_asked_for_again_on_return()
    {
        const string dead = "{\"t\":\"frame\",\"seq\":1,\"rows\":[\"bye\"],\"cursor\":{\"x\":0,\"y\":0},\"w\":10,\"h\":1,\"alt\":0,\"inMode\":0,\"dead\":1}";
        var socket = new FakeTerminalConnector { Script = [Ready, dead], StaysOpen = true };
        var page = new AgentsPageViewModel(_f.Server, _f.Clipboard, _f.Clock, _f.Catalog, connector: socket);
        page.SetShown(shown: true);
        await page.Refresh(AgentsPageFixture.Url, Token);
        Assert.True(page.OpenTerminalByKey(page.Groups.SelectMany(g => g.Rows).First(r => r.Row.Host.Pane is { Length: > 0 }).Ref));
        await Until(() => page.Terminal.IsStateEnded);
        var (ended, buttons) = (page.Terminal.EndedText, page.Terminal.CardButtons.Count);

        page.SetShown(shown: false);
        _f.Clock.Advance(TimeSpan.FromHours(1));
        page.SetShown(shown: true);

        Assert.Equal((TerminalState.Ended, ended, buttons), (page.Terminal.State, page.Terminal.EndedText, page.Terminal.CardButtons.Count));
        _ = Assert.Single(socket.Connected);
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10, Token);
        }
    }

    [Fact]
    public async Task A_new_session_opens_with_the_stored_fit_and_sends_it_after_ready()
    {
        var socket = await OpenAfterFit(100, 50);

        Assert.Equal([(100, 50)], socket.Opens.Select(o => (o.Cols, o.Rows)));
        Assert.Equal([TerminalSocketMessages.Size(100, 50)], socket.Sent);
    }

    [Fact]
    public async Task A_stored_fit_under_the_servers_floor_opens_the_next_hello_at_the_floor()
    {
        var socket = await OpenAfterFit(10, 3);

        Assert.Equal([(20, 5)], socket.Opens.Select(o => (o.Cols, o.Rows)));
        Assert.Equal([TerminalSocketMessages.Size(20, 5)], socket.Sent);
    }

    [Fact]
    public async Task A_fit_of_zero_is_not_stored_so_the_next_hello_opens_at_the_default()
    {
        var socket = await OpenAfterFit(0, 0, sends: false);

        Assert.Equal([(120, 36)], socket.Opens.Select(o => (o.Cols, o.Rows)));
    }
}

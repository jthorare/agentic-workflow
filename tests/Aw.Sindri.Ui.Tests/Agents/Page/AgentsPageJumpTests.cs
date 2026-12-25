using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Toast;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>Agents page Jump (O), Stop by two presses of X, and ended-row remove with undo (#3023).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsPageJumpTests
{
    private readonly AgentsPageFixture _f = new();
    private readonly FakeSessionStopper _stopper = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<AgentsPageViewModel> Shown(string? scenario = null)
    {
        if (scenario is not null)
        {
            _f.Serve(scenario);
        }

        var page = new AgentsPageViewModel(_f.Server, _f.Clipboard, _f.Clock, _f.Catalog, stopper: _stopper);
        page.SetShown(shown: true);
        await page.Refresh(AgentsPageFixture.Url, Token);
        return page;
    }

    [Fact]
    public async Task O_on_a_live_row_focuses_its_terminal_and_shows_the_outcome()
    {
        _f.Server.FocusBody = (_, _, _) => new RouteAnswer(HttpStatusCode.OK, """{"outcome":"focused","method":"warp","text":"Brought Warp forward","copy":null}""");
        var page = await Shown();
        _ = page.Press("J");

        var jumped = await page.JumpSelected(Token);

        Assert.True(jumped);
        Assert.Equal((1, page.SelectedKey, "Brought Warp forward"), (_f.Server.FocusCalls, _f.Server.LastFocusRef, page.ActionNotice));
        Assert.Null(_f.Clipboard.Text);
    }

    [Fact]
    public async Task O_copies_the_attach_command_and_says_so_when_focus_cannot_raise_the_terminal()
    {
        _f.Server.FocusBody = (_, _, _) => new RouteAnswer(HttpStatusCode.OK, """{"outcome":"copy","method":"none","text":"Copy the attach command","copy":["tmux","-S","/tmp/tmux-1000/default","attach","-t","=main"]}""");
        var page = await Shown();
        _ = page.Press("J");

        var jumped = await page.JumpSelected(Token);

        Assert.True(jumped);
        Assert.Equal("tmux -S /tmp/tmux-1000/default attach -t '=main'", _f.Clipboard.Text);
        Assert.Contains("Copied", page.ActionNotice, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Two_presses_of_X_within_2_seconds_stop_the_selected_session_and_name_its_process()
    {
        var page = await Shown();
        _ = page.Press("J");
        var target = page.SelectedKey!;

        var first = await page.StopSelected(Token);
        _f.Clock.Advance(TimeSpan.FromSeconds(1.5));
        var second = await page.StopSelected(Token);

        Assert.Equal((false, true, false), (first, second, page.IsStopArmed));
        Assert.Equal([target], _stopper.Stopped);
        _ = Assert.Single(_stopper.Processes);
    }

    [Fact]
    public async Task A_held_X_is_one_press_and_stops_nothing()
    {
        var page = await Shown();
        _ = page.Press("J");

        _ = page.Press("X");
        _ = page.Press("X");
        _ = page.Press("X");

        Assert.True(page.IsStopArmed);
        Assert.Empty(_stopper.Stopped);
        page.ReleaseX();
        _ = page.Press("X");
        _ = Assert.Single(_stopper.Stopped);
    }

    [Fact]
    public async Task X_after_2_seconds_or_after_moving_the_selection_does_not_stop()
    {
        var page = await Shown();
        _ = page.Press("J");
        _ = await page.StopSelected(Token);
        _f.Clock.Advance(TimeSpan.FromSeconds(2.1));

        var late = await page.StopSelected(Token);
        _ = page.Press("J");
        var afterMove = await page.StopSelected(Token);

        Assert.Equal((false, false), (late, afterMove));
        Assert.Empty(_stopper.Stopped);
    }

    [Fact]
    public async Task Esc_cancels_an_armed_stop()
    {
        var page = await Shown();
        _ = page.Press("J");
        _ = await page.StopSelected(Token);

        var handled = page.Press("Esc");

        Assert.Equal((true, false), (handled, page.IsStopArmed));
        Assert.Empty(_stopper.Stopped);
    }

    [Fact]
    public async Task X_on_an_ended_row_removes_it_and_undo_restores_it_for_5_seconds()
    {
        var page = await Shown("recently-ended");
        ToastMessage? toast = null;
        page.ShowToast = t => toast = t;
        _ = page.Press("E");
        var endedRef = page.Ended[0].Ref;
        _ = page.Press("K");

        var removed = page.Press("X");
        var countAfter = page.Ended.Count;
        _f.Clock.Advance(TimeSpan.FromSeconds(4));
        var restored = page.UndoRemoveEnded();

        Assert.Equal((true, 0, true, 1), (removed, countAfter, restored, page.Ended.Count));
        Assert.Equal(endedRef, page.Ended[0].Ref);
        Assert.Equal(5, toast?.CountdownSeconds);
    }

    [Fact]
    public async Task Undo_for_a_removed_ended_row_expires_after_5_seconds()
    {
        var page = await Shown("recently-ended");
        _ = page.Press("E");
        _ = page.Press("K");
        _ = page.Press("X");

        _f.Clock.Advance(TimeSpan.FromSeconds(5.1));

        Assert.False(page.UndoRemoveEnded());
        Assert.Empty(page.Ended);
    }
}

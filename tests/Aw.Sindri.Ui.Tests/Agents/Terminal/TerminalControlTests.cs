using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>Stop (two presses) and Interrupt in the pane header, for a session Sindri started only (#3023, #3334).</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalControlTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_session_Sindri_did_not_start_shows_neither_Stop_nor_Interrupt()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Lane());

        Assert.False(f.View.CanStop);
        Assert.False(f.View.CanInterrupt);
    }

    [Fact]
    public void A_too_big_paste_shows_its_notice_and_the_other_fates_leave_the_line_alone()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started());
        f.View.NoteFate(TerminalKeyFate.Sent);
        f.View.NoteFate(TerminalKeyFate.Dropped);
        var quiet = f.View.ControlLine;

        f.View.NoteFate(TerminalKeyFate.TooBig);

        var shown = f.View.ControlLine;
        f.View.NoteFate(TerminalKeyFate.Sent);

        Assert.Equal((string.Empty, "Paste too big to send", string.Empty), (quiet, shown, f.View.ControlLine));
    }

    [Fact]
    public void A_session_Sindri_started_shows_both_while_the_pane_is_live()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started());

        Assert.True(f.View.CanStop);
        Assert.True(f.View.CanInterrupt);
    }

    [Fact]
    public void Interrupt_is_not_offered_when_there_is_no_live_pane_but_Stop_stays_in_Take_it_back()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started());
        f.View.SocketClosed(4001);

        Assert.False(f.View.CanInterrupt);
        Assert.True(f.View.CanStop);
    }

    [Fact]
    public async Task The_first_press_only_asks_and_the_label_says_press_again()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started());
        Assert.Equal(("Stop…", "TerminalStop"), (f.View.StopLabel, f.View.StopAutomationId));

        var stopped = await f.View.PressStop(Token);

        Assert.False(stopped);
        Assert.Empty(f.Control.Stopped);
        Assert.Equal(("Stop? Press again", "TerminalStopConfirm", true), (f.View.StopLabel, f.View.StopAutomationId, f.View.IsStopArmed));
    }

    [Fact]
    public async Task The_second_press_inside_2_seconds_stops_the_session()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started("qa"));
        _ = await f.View.PressStop(Token);
        f.Clock.Advance(TimeSpan.FromSeconds(1.9));

        var stopped = await f.View.PressStop(Token);

        Assert.True(stopped);
        Assert.Equal(["session:claude-code/qa"], f.Control.Stopped);
        Assert.False(f.View.IsStopArmed);
    }

    [Fact]
    public async Task A_second_press_after_2_seconds_asks_again_and_stops_nothing()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started());
        _ = await f.View.PressStop(Token);
        f.Clock.Advance(TimeSpan.FromSeconds(2.1));

        var stopped = await f.View.PressStop(Token);

        Assert.False(stopped);
        Assert.Empty(f.Control.Stopped);
        Assert.True(f.View.IsStopArmed);
    }

    [Fact]
    public async Task Tick_after_2_seconds_puts_the_label_back()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started());
        _ = await f.View.PressStop(Token);
        f.Clock.Advance(TimeSpan.FromSeconds(2.1));

        f.View.Tick();

        Assert.Equal(("Stop…", false), (f.View.StopLabel, f.View.IsStopArmed));
    }

    [Fact]
    public async Task What_the_agent_still_runs_is_named_before_the_second_press_and_leaves_time_to_read_it()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started("qa"));
        f.Control.Running = new(["npm run dev", "sleep 600"], More: 1);

        _ = await f.View.PressStop(Token);
        var asked = f.View.ControlLine;
        f.Clock.Advance(TimeSpan.FromSeconds(7));
        var stopped = await f.View.PressStop(Token);

        Assert.Equal("It still runs npm run dev and sleep 600 and 1 more. A stop ends that too.", asked);
        Assert.True(stopped);
        Assert.Equal("Stopped. Its conversation is kept.", f.View.ControlLine);
    }

    [Fact]
    public async Task An_ask_that_runs_out_takes_its_line_away()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started());
        f.Control.Running = null;
        _ = await f.View.PressStop(Token);
        var asked = f.View.ControlLine;

        f.Clock.Advance(TimeSpan.FromSeconds(8.1));
        f.View.Tick();

        Assert.Equal(("Couldn't check what it still runs. A stop ends that too.", string.Empty, "Stop…"), (asked, f.View.ControlLine, f.View.StopLabel));
    }

    [Fact]
    public async Task While_it_stops_the_button_says_so_and_takes_no_press()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started("qa"));
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Control.Hold = hold.Task;
        f.Control.Gone = true;
        _ = await f.View.PressStop(Token);

        var stop = f.View.PressStop(Token);
        var during = (f.View.StopLabel, f.View.TakesStop);
        var again = await f.View.PressStop(Token);
        hold.SetResult();

        Assert.True(await stop);
        Assert.False(again);
        Assert.Equal(("Stopping…", false), during);
        Assert.Equal(["session:claude-code/qa"], f.Control.Stopped);
        Assert.Equal(("It had ended already.", true), (f.View.ControlLine, f.View.TakesStop));
    }

    [Fact]
    public async Task An_answer_that_comes_after_a_switch_says_nothing_about_the_other_session()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started("a"));
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Control.Hold = hold.Task;
        _ = await f.View.PressStop(Token);
        var stop = f.View.PressStop(Token);

        f.View.SwitchTo(TerminalFixture.Started("b"));
        hold.SetResult();

        Assert.True(await stop);
        Assert.Equal((string.Empty, true), (f.View.ControlLine, f.View.TakesStop));
    }

    [Fact]
    public async Task Switching_to_another_row_drops_the_ask()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started("a"));
        _ = await f.View.PressStop(Token);

        f.View.SwitchTo(TerminalFixture.Started("b"));

        Assert.False(f.View.IsStopArmed);
    }

    [Fact]
    public async Task A_refused_stop_says_so_and_a_session_that_is_not_ours_is_never_stopped()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started());
        f.Control.Refuse = true;
        _ = await f.View.PressStop(Token);

        var stopped = await f.View.PressStop(Token);

        Assert.False(stopped);
        Assert.Equal("Couldn't stop it.", f.View.ControlLine);
        var lane = new TerminalFixture().Attached(TerminalFixture.Lane());
        _ = await lane.View.PressStop(Token);
        _ = await lane.View.PressStop(Token);
        Assert.Empty(lane.Control.Stopped);
    }

    [Fact]
    public async Task Interrupt_sends_Ctrl_C_to_that_session_once_per_press()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Started("qa"));

        var sent = await f.View.PressInterrupt(Token);

        Assert.True(sent);
        Assert.Equal(["session:claude-code/qa"], f.Control.Interrupted);
    }

    [Fact]
    public async Task Interrupt_on_a_session_that_is_not_ours_sends_nothing()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Lane());

        var sent = await f.View.PressInterrupt(Token);

        Assert.False(sent);
        Assert.Empty(f.Control.Interrupted);
    }
}

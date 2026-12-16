using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The capture rate of an open pane (boards spec PR 4, F5): 15 a second with focus, 5 a second on screen, paused off screen, and a capture that changed nothing is not a frame.</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalPollTests
{
    [Fact]
    public void A_focused_pane_is_captured_15_times_a_second()
    {
        var step = TerminalPoll.Next(PaneAttention.Focused, changed: true);

        Assert.True(step.Emit);
        Assert.Equal(TimeSpan.FromSeconds(1.0 / 15), step.Wait);
        Assert.InRange(step.Wait!.Value.TotalMilliseconds, 66, 67);
    }

    [Fact]
    public void A_visible_pane_without_focus_is_captured_5_times_a_second()
    {
        var step = TerminalPoll.Next(PaneAttention.Visible, changed: true);

        Assert.True(step.Emit);
        Assert.Equal(TimeSpan.FromMilliseconds(200), step.Wait);
    }

    [Fact]
    public void A_pane_off_screen_is_paused_and_has_no_next_capture()
    {
        Assert.Null(TerminalPoll.Interval(PaneAttention.Hidden));
        Assert.Null(TerminalPoll.Next(PaneAttention.Hidden, changed: false).Wait);
        Assert.Null(TerminalPoll.Next(PaneAttention.Hidden, changed: true).Wait);
    }

    [Theory]
    [InlineData(PaneAttention.Focused)]
    [InlineData(PaneAttention.Visible)]
    [InlineData(PaneAttention.Hidden)]
    public void A_capture_that_changed_nothing_is_skipped_and_keeps_the_rate(PaneAttention attention)
    {
        var same = TerminalPoll.Next(attention, changed: false);

        Assert.False(same.Emit);
        Assert.Equal(TerminalPoll.Interval(attention), same.Wait);
    }

    [Fact]
    public void A_capture_a_key_woke_off_screen_still_goes_out_when_it_changed()
    {
        Assert.True(TerminalPoll.Next(PaneAttention.Hidden, changed: true).Emit);
    }

    [Fact]
    public void An_attention_outside_the_three_is_paused()
    {
        Assert.Null(TerminalPoll.Interval((PaneAttention)99));
    }
}

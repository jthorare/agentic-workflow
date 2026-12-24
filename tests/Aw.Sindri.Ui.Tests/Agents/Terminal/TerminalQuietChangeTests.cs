using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>A live terminal raises what changed and no more (issue 5997): a frame its rows, and a tick nothing while nothing waits on the clock.</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalQuietChangeTests
{
    private readonly TerminalFixture _f = new TerminalFixture().Attached(TerminalFixture.Lane());
    private readonly List<string?> _raised = [];

    public TerminalQuietChangeTests()
    {
        _f.View.PropertyChanged += (_, e) => _raised.Add(e.PropertyName);
    }

    [Fact]
    public void A_frame_on_a_live_screen_raises_only_its_rows()
    {
        _f.View.FrameReceived(["the next screen"], dead: false);

        Assert.Equal([nameof(TerminalViewViewModel.Rows)], _raised, StringComparer.Ordinal);
        Assert.Equal("the next screen", _f.View.Rows[0]);
    }

    [Fact]
    public void A_tick_on_a_live_terminal_raises_nothing()
    {
        _f.View.Tick();

        Assert.Empty(_raised);
    }

    [Fact]
    public void A_tick_still_counts_down_to_the_next_retry()
    {
        _f.View.SocketDropped();
        _raised.Clear();

        _f.View.Tick();

        Assert.Contains(nameof(TerminalViewViewModel.RetryIn), _raised, StringComparer.Ordinal);
    }

    [Fact]
    public void The_first_frame_after_a_drop_raises_that_the_screen_is_live_again()
    {
        _f.View.SocketDropped();
        _ = _f.View.Ready();
        _raised.Clear();

        _f.View.FrameReceived(["back"], dead: false);

        Assert.False(_f.View.IsDimmed);
        Assert.Contains(nameof(TerminalViewViewModel.IsDimmed), _raised, StringComparer.Ordinal);
    }
}

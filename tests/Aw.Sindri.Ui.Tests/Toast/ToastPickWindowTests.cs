using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Toast;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Toast;

/// <summary>A pick's Undo window runs from the pick, not from the moment its toast shows (#5435): Sindri refuses the Undo after it.</summary>
[Lane(TestLane.Unit)]
public sealed class ToastPickWindowTests
{
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private ToastHostViewModel Host() => new(_clock, macOS: false);

    private static ToastMessage Pick(string text) => new(text, () => Task.FromResult<string?>(null), ToastKind.Pick, 10);

    private void Wait(double seconds)
    {
        for (var tenths = (int)Math.Round(seconds * 10, MidpointRounding.AwayFromZero); tenths > 0; tenths--)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(100));
        }
    }

    [Fact]
    public void A_pick_that_waited_counts_down_only_what_is_left_of_its_window()
    {
        var host = Host();
        host.Show(Pick("Kept A."));
        Wait(5);
        host.Show(Pick("Kept B."));

        Wait(5);
        Assert.Equal(("Kept B.", "Undo (5 s)", true), (host.Text, host.UndoLabel, host.CanUndo));
        Assert.Equal("Kept B. Undo with Control Z within 5 seconds", host.Announcement);
        Wait(4);
        Assert.Equal(("Undo (1 s)", true), (host.UndoLabel, host.CanUndo));
        Wait(1);
        Assert.Equal((false, false), (host.IsShown, host.CanUndo));   // 15 s: Sindri's window for B has closed
    }

    [Fact]
    public void A_pick_made_between_two_seconds_keeps_its_Undo_until_its_window_ends_and_no_longer()
    {
        var host = Host();
        host.Show(Pick("Kept A."));
        Wait(5.4);
        host.Show(Pick("Kept B."));

        Wait(9.8);
        Assert.Equal(("Kept B.", true), (host.Text, host.CanUndo));   // 15.2 s
        Wait(0.3);
        Assert.False(host.CanUndo);                                   // 15.5 s
    }

    [Fact]
    public void A_pick_whose_window_ended_while_it_waited_still_says_what_was_kept_but_offers_no_Undo()
    {
        var host = Host();
        host.Show(Pick("Kept A."));
        host.Show(Pick("Kept B."));

        Wait(10);

        Assert.Equal(("Kept B.", false, false), (host.Text, host.HasUndo, host.IsPickOpen));
        Assert.Equal("Kept B.", host.Announcement);
        Wait(10);
        Assert.False(host.IsShown);
    }

    [Fact]
    public void A_pick_that_can_still_be_undone_goes_before_one_whose_window_ended()
    {
        var host = Host();
        host.Show(Pick("Kept A."));
        host.Show(Pick("Kept B."));
        Wait(8);
        host.Show(Pick("Kept C."));

        Wait(2);
        Assert.Equal(("Kept C.", "Undo (8 s)"), (host.Text, host.UndoLabel));
        Wait(8);
        Assert.Equal(("Kept B.", false, 0), (host.Text, host.HasUndo, host.PendingCount));
    }
}

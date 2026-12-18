using Avalonia.Input;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Toast;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Toast;

/// <summary>The shell's one toast slot (todo spec §3.3, D11): replace, a pick that is never replaced, the countdown, the pause, Ctrl+Z, Esc.</summary>
[Lane(TestLane.Unit)]
public sealed class ToastHostTests
{
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly List<string> _undone = [];

    private ToastHostViewModel Host(bool macOS = false) => new(_clock, macOS);

    private ToastMessage Plain(string text) => new(text, () =>
    {
        _undone.Add(text);
        return Task.FromResult<string?>(null);
    });

    private ToastMessage Pick(string text, int seconds = 10) => new(text, () =>
    {
        _undone.Add(text);
        return Task.FromResult<string?>(null);
    }, ToastKind.Pick, seconds);

    private void Wait(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
        }
    }

    [Fact]
    public async Task A_newer_toast_replaces_an_older_one_and_only_the_newest_Undo_works()
    {
        var host = Host();
        host.Show(Plain("Done."));
        host.Show(Plain("Removed."));

        Assert.Equal("Removed.", host.Text);
        Assert.True(await host.Undo());
        Assert.Equal(["Removed."], _undone);
        Assert.False(host.IsShown);
        Assert.False(await host.Undo());   // the older one's Undo is gone with its toast
    }

    [Fact]
    public void A_plain_toast_ends_after_10_s()
    {
        var host = Host();
        host.Show(Plain("Done."));

        Wait(9);
        Assert.True(host.IsShown);
        Wait(1);
        Assert.False(host.IsShown);
    }

    [Fact]
    public void A_pick_toast_is_never_replaced_and_a_newer_toast_waits_until_its_window_closes()
    {
        var host = Host();
        host.Show(Pick("Kept Obsidian's version."));
        Wait(3);
        host.Show(Plain("Done."));

        Assert.Equal("Kept Obsidian's version.", host.Text);
        Assert.Equal(1, host.PendingCount);

        Wait(6);
        Assert.Equal("Kept Obsidian's version.", host.Text);   // 9 s in
        Wait(1);
        Assert.Equal("Done.", host.Text);                     // the window closed: the waiting toast shows
        Assert.False(host.IsPickOpen);
        Assert.Equal(0, host.PendingCount);
    }

    [Fact]
    public void Of_several_toasts_waiting_the_newest_plain_one_wins_and_a_pick_is_kept()
    {
        var host = Host();
        host.Show(Pick("first pick"));
        host.Show(Plain("a"));
        host.Show(Plain("b"));
        host.Show(Pick("second pick"));
        host.Show(Plain("c"));

        Wait(10);
        Assert.Equal("second pick", host.Text);   // the waiting plain toasts before it were replaced by it
        Wait(10);
        Assert.Equal("c", host.Text);
    }

    [Fact]
    public async Task A_background_notice_waits_behind_a_toast_with_Undo_and_shows_after_it()
    {
        var host = Host();
        host.Show(Plain("Done."));
        host.Show(Notice());

        Assert.Equal(("Done.", true, 1), (host.Text, host.CanUndo, host.PendingCount));
        Assert.True(await host.Undo());

        Assert.Equal(["Done."], _undone);
        Assert.Equal(("Background.", false, 0), (host.Text, host.HasUndo, host.PendingCount));
    }

    [Fact]
    public void A_background_notice_shows_when_the_Undo_window_it_waited_behind_ends()
    {
        var host = Host();
        host.Show(Plain("Done."));
        host.Show(Notice());

        Wait(9);
        Assert.Equal("Done.", host.Text);
        Wait(1);
        Assert.Equal("Background.", host.Text);
    }

    [Fact]
    public void A_waiting_notice_outlives_a_newer_toast_and_two_of_them_show_once()
    {
        var host = Host();
        host.Show(Plain("Done."));
        host.Show(Notice());
        host.Show(Notice());
        host.Show(Plain("Removed."));

        Assert.Equal(("Removed.", 1), (host.Text, host.PendingCount));
        Wait(10);
        Assert.Equal("Background.", host.Text);
        Wait(10);
        Assert.False(host.IsShown);
    }

    [Fact]
    public void A_background_notice_replaces_a_toast_without_Undo_at_once()
    {
        var host = Host();
        host.Show(new ToastMessage("Nothing to undo."));
        host.Show(Notice());

        Assert.Equal(("Background.", 0), (host.Text, host.PendingCount));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Behind_a_pick_a_notice_and_a_toast_with_Undo_both_wait_and_the_notice_goes_last(bool noticeFirst)
    {
        var host = Host();
        host.Show(Pick("Kept mine."));
        ToastMessage[] waiting = noticeFirst ? [Notice(), Plain("Done.")] : [Plain("Done."), Notice()];
        foreach (var toast in waiting)
        {
            host.Show(toast);
        }

        host.Show(Notice());   // a second notice takes the first one's place

        Assert.Equal(("Kept mine.", 2), (host.Text, host.PendingCount));
        Wait(10);
        Assert.Equal(("Done.", true), (host.Text, host.CanUndo));
        Wait(10);
        Assert.Equal(("Background.", 0), (host.Text, host.PendingCount));
        Wait(10);
        Assert.False(host.IsShown);
    }

    [Fact]
    public void A_pick_that_waits_goes_before_a_waiting_notice()
    {
        var host = Host();
        host.Show(Pick("first pick"));
        host.Show(Notice());
        host.Show(Pick("second pick"));

        Wait(10);
        Assert.Equal("second pick", host.Text);
        Wait(10);
        Assert.Equal("Background.", host.Text);
    }

    [Fact]
    public async Task A_failed_Undo_shows_its_reason_for_its_full_time_and_the_waiting_notice_after_it()
    {
        var host = Host();
        host.Show(new ToastMessage("Done.", () => Task.FromResult<string?>("Changed since.")));
        host.Show(Notice());

        Assert.True(await host.Undo());

        Assert.Equal(("Couldn't undo: Changed since.", 1), (host.Text, host.PendingCount));
        Wait(9);
        Assert.Equal("Couldn't undo: Changed since.", host.Text);
        Wait(1);
        Assert.Equal("Background.", host.Text);
        Wait(9);
        Assert.True(host.IsShown);
        Wait(1);
        Assert.False(host.IsShown);
    }

    [Fact]
    public async Task A_failed_Undo_of_a_pick_keeps_the_toast_with_Undo_that_waited()
    {
        var host = Host();
        host.Show(new ToastMessage("Kept mine.", () => Task.FromResult<string?>("Changed since."), ToastKind.Pick, 10));
        host.Show(Plain("Done."));

        Assert.True(await host.Undo());

        Assert.Equal("Couldn't undo: Changed since.", host.Text);
        Wait(10);
        Assert.Equal(("Done.", true), (host.Text, host.CanUndo));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Changed since.")]
    public async Task Toasts_that_arrive_while_an_Undo_runs_wait_for_it_and_drop_nothing(string? failure)
    {
        var host = Host();
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.None);   // the host resumes on this thread: with no UI context its timer may run on no other
        host.Show(new ToastMessage("Kept mine.", () => answer.Task, ToastKind.Pick, 10));
        host.Show(Plain("Done."));
        host.Show(Notice());

        var undo = host.Undo();
        host.Show(Plain("Removed."));
        host.Show(Notice());
        Assert.Equal((false, 3), (host.IsShown, host.PendingCount));
        Assert.False(await host.Undo());   // nothing on screen to undo
        answer.SetResult(failure);
        Assert.True(await undo);

        if (failure is not null)
        {
            Assert.Equal("Couldn't undo: Changed since.", host.Text);
            Wait(10);
        }

        Assert.Equal(("Done.", true), (host.Text, host.CanUndo));
        Wait(10);
        Assert.Equal(("Removed.", true), (host.Text, host.CanUndo));
        Wait(10);
        Assert.Equal(("Background.", 0), (host.Text, host.PendingCount));
    }

    [Fact]
    public async Task A_second_pick_shows_as_soon_as_Undo_is_pressed_and_the_failure_after_it()
    {
        var host = Host();
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.None);
        host.Show(PickUndoneBy(answer));
        host.Show(Pick("Kept B."));
        host.Show(Plain("Done."));
        host.Show(Notice());

        var undo = host.Undo();

        Assert.Equal(("Kept B.", true, 10), (host.Text, host.CanUndo, host.Remaining));   // Sindri takes a pick's Undo for 10 s only, so its toast never waits for another's Undo
        answer.SetResult("Changed since.");
        Assert.True(await undo);
        Assert.Equal(("Kept B.", 3), (host.Text, host.PendingCount));
        Wait(10);
        Assert.Equal("Couldn't undo: Changed since.", host.Text);
        Wait(9);
        Assert.Equal("Couldn't undo: Changed since.", host.Text);
        Wait(1);
        Assert.Equal(("Done.", true), (host.Text, host.CanUndo));
        Wait(10);
        Assert.Equal(("Background.", 0), (host.Text, host.PendingCount));
    }

    [Fact]
    public async Task A_pick_that_arrives_while_a_failing_Undo_runs_shows_at_once_and_the_failure_after_it()
    {
        var host = Host();
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.None);
        host.Show(PickUndoneBy(answer));

        var undo = host.Undo();
        host.Show(Plain("Done."));
        host.Show(Pick("Kept B."));

        Assert.Equal(("Kept B.", true), (host.Text, host.CanUndo));
        answer.SetResult("Changed since.");
        Assert.True(await undo);
        Assert.Equal("Kept B.", host.Text);
        Wait(10);
        Assert.Equal("Couldn't undo: Changed since.", host.Text);
        Wait(10);
        Assert.Equal(("Done.", 0), (host.Text, host.PendingCount));
    }

    [Fact]
    public async Task A_pick_whose_window_ends_while_an_Undo_runs_lets_nothing_else_show_before_the_answer()
    {
        var host = Host();
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.None);
        host.Show(PickUndoneBy(answer));
        var undo = host.Undo();
        host.Show(Pick("Kept B."));
        host.Show(Plain("Done."));

        Wait(10);
        Assert.Equal((false, 1), (host.IsShown, host.PendingCount));

        answer.SetResult("Changed since.");
        Assert.True(await undo);
        Assert.Equal(("Couldn't undo: Changed since.", 1), (host.Text, host.PendingCount));
    }

    [Fact]
    public async Task Two_Undos_that_run_at_once_and_fail_both_say_why()
    {
        var host = Host();
        var first = new TaskCompletionSource<string?>(TaskCreationOptions.None);
        var second = new TaskCompletionSource<string?>(TaskCreationOptions.None);
        host.Show(PickUndoneBy(first));
        host.Show(PickUndoneBy(second));
        var one = host.Undo();
        var two = host.Undo();

        first.SetResult("first reason");
        Assert.True(await one);
        Assert.False(host.IsShown);   // the second Undo still runs
        second.SetResult("second reason");
        Assert.True(await two);

        Assert.Equal("Couldn't undo: first reason", host.Text);
        Wait(10);
        Assert.Equal("Couldn't undo: second reason", host.Text);
    }

    [Fact]
    public async Task A_waiting_failure_is_not_replaced_by_a_newer_toast()
    {
        var host = Host();
        host.Show(new ToastMessage("Kept A.", () => Task.FromResult<string?>("Changed since."), ToastKind.Pick, 10));
        host.Show(Pick("Kept B."));
        Assert.True(await host.Undo());

        host.Show(Plain("Done."));

        Wait(10);
        Assert.Equal("Couldn't undo: Changed since.", host.Text);
        Wait(10);
        Assert.Equal("Done.", host.Text);
    }

    [Fact]
    public async Task A_pick_that_arrives_while_Couldnt_undo_is_on_screen_shows_at_once_with_its_Undo()
    {
        var host = Host();
        host.Show(new ToastMessage("Done.", () => Task.FromResult<string?>("Changed since.")));
        Assert.True(await host.Undo());
        Assert.Equal("Couldn't undo: Changed since.", host.Text);

        host.Show(Pick("Kept B."));

        Assert.Equal(("Kept B.", "Undo (10 s)", true, 0), (host.Text, host.UndoLabel, host.CanUndo, host.PendingCount));
    }

    [Fact]
    public async Task An_Undo_that_works_while_a_second_pick_is_on_screen_shows_no_failure_and_leaves_that_pick_alone()
    {
        var host = Host();
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.None);
        host.Show(PickUndoneBy(answer));
        var undo = host.Undo();
        host.Show(Pick("Kept B."));
        Wait(2);

        answer.SetResult(null);
        Assert.True(await undo);

        Assert.Equal(("Kept B.", "Undo (8 s)", true, 0), (host.Text, host.UndoLabel, host.CanUndo, host.PendingCount));
        Wait(8);
        Assert.False(host.IsShown);
    }

    [Fact]
    public void A_newer_plain_toast_never_drops_a_waiting_pick_whose_window_ended()
    {
        var host = Host();
        host.Show(Pick("Kept A."));
        host.Show(Pick("Kept B.", 3));
        Wait(5);
        host.Show(Plain("Done."));

        Wait(5);
        Assert.Equal(("Kept B.", false, 1), (host.Text, host.HasUndo, host.PendingCount));
        Wait(10);
        Assert.Equal(("Done.", true), (host.Text, host.CanUndo));
    }

    [Fact]
    public void A_plain_toast_that_shows_at_once_drops_the_older_plain_one_that_waits()
    {
        var host = Host();
        host.Show(Pick("Kept A."));
        host.Show(Pick("Kept B.", 10));
        Wait(5);
        host.Show(Plain("Done: todo X."));
        Wait(5);
        Assert.Equal(("Kept B.", false, 1), (host.Text, host.HasUndo, host.PendingCount));   // its window ended while it waited, so it is a plain toast now
        Wait(2);

        host.Show(Plain("Done: todo Y."));

        Assert.Equal(("Done: todo Y.", true, 0), (host.Text, host.CanUndo, host.PendingCount));
        Wait(10);
        Assert.False(host.IsShown);   // X's Undo does not come back after Y's
    }

    [Fact]
    public void A_pick_that_waited_until_its_last_second_says_one_second()
    {
        var host = Host();
        host.Show(Pick("Kept A."));
        Wait(1);
        host.Show(Pick("Kept B."));

        Wait(9);

        Assert.Equal("Kept B. Undo with Control Z within 1 second", host.Announcement);
    }

    [Fact]
    public async Task While_an_Undo_runs_a_waiting_pick_whose_window_ended_stays_behind_it()
    {
        var host = Host();
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.None);
        host.Show(PickUndoneBy(answer));
        host.Show(Pick("Kept B.", 3));
        Wait(5);

        var undo = host.Undo();
        Assert.Equal((false, 1), (host.IsShown, host.PendingCount));
        answer.SetResult("Changed since.");
        Assert.True(await undo);

        Assert.Equal(("Kept B.", false, 1), (host.Text, host.HasUndo, host.PendingCount));
        Wait(10);
        Assert.Equal("Couldn't undo: Changed since.", host.Text);
    }

    [Fact]
    public async Task A_notice_that_comes_after_a_failure_waits_for_its_full_time()
    {
        var host = Host();
        host.Show(new ToastMessage("Done.", () => Task.FromResult<string?>("Changed since.")));
        Assert.True(await host.Undo());
        Wait(1);

        host.Show(Notice());

        Wait(8);
        Assert.Equal("Couldn't undo: Changed since.", host.Text);
        Wait(1);
        Assert.Equal("Background.", host.Text);
    }

    [Fact]
    public async Task A_notice_that_comes_while_another_one_waits_behind_a_failure_shows_once()
    {
        var host = Host();
        host.Show(new ToastMessage("Done.", () => Task.FromResult<string?>("Changed since.")));
        host.Show(Notice());
        Assert.True(await host.Undo());

        host.Show(Notice());

        Assert.Equal(("Couldn't undo: Changed since.", 1), (host.Text, host.PendingCount));
        Wait(10);
        Assert.Equal(("Background.", 0), (host.Text, host.PendingCount));
    }

    private static ToastMessage PickUndoneBy(TaskCompletionSource<string?> answer) => new("Kept A.", () => answer.Task, ToastKind.Pick, 10);

    private static ToastMessage Notice() => new("Background.") { WaitsForUndo = true };

    [Fact]
    public void A_pick_toast_counts_down_each_second()
    {
        var host = Host();
        host.Show(Pick("Kept Obsidian's version."));
        Assert.Equal("Undo (10 s)", host.UndoLabel);

        Wait(1);
        Assert.Equal("Undo (9 s)", host.UndoLabel);
        Wait(8);
        Assert.Equal("Undo (1 s)", host.UndoLabel);
        Wait(1);
        Assert.False(host.IsShown);
    }

    [Fact]
    public void A_pick_toast_never_pauses()
    {
        var host = Host();
        host.Show(Pick("Kept Obsidian's version."));
        host.SetPointerOver(over: true);
        host.SetFocused(focused: true);

        Wait(4);
        Assert.False(host.IsPaused);
        Assert.Equal("Undo (6 s)", host.UndoLabel);
    }

    [Fact]
    public void A_plain_toast_with_Undo_pauses_while_the_pointer_or_focus_is_on_it()
    {
        var host = Host();
        host.Show(Plain("Done."));
        Wait(4);

        host.SetPointerOver(over: true);
        Wait(30);
        Assert.True(host.IsShown);
        Assert.Equal(6, host.Remaining);

        host.SetPointerOver(over: false);
        host.SetFocused(focused: true);
        Wait(30);
        Assert.Equal(6, host.Remaining);

        host.SetFocused(focused: false);
        Wait(6);
        Assert.False(host.IsShown);
    }

    [Fact]
    public void A_plain_toast_without_Undo_does_not_pause()
    {
        var host = Host();
        host.Show(new ToastMessage("Sindri isn't running. Start it, then add the todo."));
        host.SetPointerOver(over: true);

        Wait(10);
        Assert.False(host.IsShown);
    }

    [Fact]
    public async Task Ctrl_Z_runs_the_visible_toasts_Undo_outside_a_text_field()
    {
        var host = Host();
        host.Show(Plain("Done."));

        Assert.True(host.PressUndoKey(inTextField: false));
        await Task.Yield();
        Assert.Equal(["Done."], _undone);
        Assert.False(host.IsShown);
        Assert.False(host.PressUndoKey(inTextField: false));   // nothing shows now
    }

    [Fact]
    public void Ctrl_Z_in_a_text_field_does_nothing_of_ours()
    {
        var host = Host();
        host.Show(Plain("Done."));

        Assert.False(host.PressUndoKey(inTextField: true));
        Assert.Empty(_undone);
        Assert.True(host.IsShown);
    }

    [Fact]
    public void The_Undo_key_is_Control_Z_and_on_macOS_Command_Z()
    {
        Assert.True(ShellWindow.IsToastUndoKey(Key.Z, KeyModifiers.Control, macOS: false));
        Assert.False(ShellWindow.IsToastUndoKey(Key.Z, KeyModifiers.Meta, macOS: false));
        Assert.True(ShellWindow.IsToastUndoKey(Key.Z, KeyModifiers.Meta, macOS: true));
        Assert.False(ShellWindow.IsToastUndoKey(Key.Z, KeyModifiers.Control | KeyModifiers.Shift, macOS: false));
        Assert.False(ShellWindow.IsToastUndoKey(Key.Y, KeyModifiers.Control, macOS: false));
    }

    [Fact]
    public void Esc_dismisses_a_plain_toast_only_while_focus_is_on_it()
    {
        var host = Host();
        host.Show(Plain("Done."));

        Assert.False(host.PressEscape(focusOnToast: false));
        Assert.True(host.IsShown);

        Assert.True(host.PressEscape(focusOnToast: true));
        Assert.False(host.IsShown);
    }

    [Fact]
    public void A_dismissed_pick_toast_hides_but_its_window_still_runs_to_the_end()
    {
        var host = Host();
        host.Show(Pick("Kept Obsidian's version."));
        Wait(2);

        Assert.True(host.PressEscape(focusOnToast: true));
        Assert.False(host.IsShown);
        Assert.True(host.IsPickOpen);
        Assert.False(host.PressUndoKey(inTextField: false));   // hidden: no Undo from the keyboard

        host.Show(Plain("Done."));   // still waits behind the hidden window
        Wait(7);
        Assert.False(host.IsShown);
        Assert.True(host.IsPickOpen);
        Wait(1);
        Assert.Equal("Done.", host.Text);
        Assert.False(host.IsPickOpen);
    }

    [Fact]
    public async Task Undoing_a_pick_closes_its_window_and_shows_the_toast_that_waited()
    {
        var host = Host();
        host.Show(Pick("Kept Obsidian's version."));
        host.Show(Plain("Done."));

        Assert.True(await host.Undo());
        Assert.Equal(["Kept Obsidian's version."], _undone);
        Assert.Equal("Done.", host.Text);
    }

    [Fact]
    public void The_polite_region_says_the_key_once_and_a_pick_adds_its_window()
    {
        var host = Host();
        var spoken = new List<string>();
        host.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ToastHostViewModel.Announcement) && host.Announcement.Length > 0)
            {
                spoken.Add(host.Announcement);
            }
        };

        host.Show(Plain("Done."));
        Wait(3);   // the ticks say nothing
        Assert.Equal(["Done. Undo with Control Z"], spoken);
        Assert.True(host.IsAnnouncing);

        host.Show(Plain("Done."));   // the same words again are spoken again
        Assert.Equal(2, spoken.Count);

        host.Show(Pick("Kept Obsidian's version."));
        Assert.Equal("Kept Obsidian's version. Undo with Control Z within 10 seconds", spoken[^1]);
    }

    [Fact]
    public void On_macOS_the_words_name_Command_Z()
    {
        var host = Host(macOS: true);
        host.Show(Plain("Done."));

        Assert.Equal("Done. Undo with Command Z", host.Announcement);
        Assert.Equal("Undo (⌘Z)", host.UndoLabel);
    }

    [Fact]
    public void A_plain_toast_that_starts_while_the_pointer_is_on_the_host_is_paused()
    {
        var host = Host();
        host.SetPointerOver(over: true);

        host.Show(Plain("Done."));

        Assert.True(host.IsPaused);
    }

    [Fact]
    public void A_toast_that_waited_behind_a_pick_starts_paused_when_focus_is_on_the_host()
    {
        var host = Host();
        host.Show(Pick("Kept mine.", 3));
        host.Show(Plain("Done."));
        host.SetFocused(focused: true);

        Wait(3);

        Assert.Equal(("Done.", true), (host.Text, host.IsPaused));
    }

    [Fact]
    public async Task An_Undo_that_throws_shows_Couldnt_undo_with_the_reason_in_a_plain_toast()
    {
        var host = Host();
        host.Show(new ToastMessage("Done.", () => throw new InvalidOperationException("gone")));

        Assert.True(await host.Undo());

        Assert.Equal(("Couldn't undo: gone", false), (host.Text, host.HasUndo));
    }

    [Fact]
    public async Task An_Undo_that_returns_a_reason_shows_it_the_same_way()
    {
        var host = Host();
        host.Show(new ToastMessage("Done.", () => Task.FromResult<string?>("Changed since.")));

        Assert.True(await host.Undo());

        Assert.Equal(("Couldn't undo: Changed since.", false), (host.Text, host.HasUndo));
    }
}

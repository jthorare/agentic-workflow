using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Closing and opening the phone in the middle of something.</summary>
public sealed partial class LargestTextScrollTests
{
    [Fact]
    public Task A_half_written_prompt_keeps_its_words_focus_and_cursor_through_folds() => OnUi(1, () =>
    {
        var (window, view) = Open("9-start", open: false);
        var box = Shown<TextBox>(view).Single();
        Assert.True(box.Focus());
        (box.Text, box.CaretIndex) = ("half a prompt", 4);

        foreach (var open in (bool[])[true, false])
        {
            Resize(window, open);
            Assert.Same(box, Assert.Single(Shown<TextBox>(view)));
            Assert.Equal((true, "half a prompt", 4), (box.IsFocused, box.Text, box.CaretIndex));
        }

        window.Close();
    });

    [Fact]
    public Task The_list_open_in_the_start_form_stays_open_through_folds() => OnUi(1, () =>
    {
        var (window, view) = Open("9j-start-repos", open: false);

        foreach (var open in (bool[])[true, false])
        {
            Resize(window, open);
            _ = Assert.Single(Shown<TextBlock>(view), static t => string.Equals(t.Text, "shop-web", StringComparison.Ordinal));
        }

        window.Close();
    });

    // why: nothing on purpose clears the password here, so it stays in its box
    [Fact]
    public Task The_computer_form_keeps_what_was_typed_and_the_password_through_folds() => OnUi(1, () =>
    {
        var (window, view) = Open("2-add-computer", open: false);
        var boxes = Shown<TextBox>(view).ToList();
        var password = boxes.Single(static b => string.Equals(b.Name, "PasswordBox", StringComparison.Ordinal));
        boxes[0].Text = "my mac";
        Assert.True(password.Focus());
        password.Text = "not a real one";

        foreach (var open in (bool[])[true, false])
        {
            Resize(window, open);
            Assert.Equal(boxes, Shown<TextBox>(view));
            Assert.Equal(("my mac", "not a real one", true), (boxes[0].Text, password.Text, password.IsFocused));
        }

        window.Close();
    });

    [Fact]
    public Task A_fold_keeps_the_notification_switch_and_flips_nothing() => OnUi(1, () =>
    {
        var taps = 0;
        var page = new NoticesViewModel(static () => Task.CompletedTask, static () => { }, static () => { });
        page.Show(refused: false, [new NoticeRow(ComputerId.Create("studio").Value, "studio-mac", "On", true, new PhoneCommand(() => taps++))]);
        var (window, view) = Holding(page);
        var knob = Assert.Single(Shown<ToggleSwitch>(view));

        foreach (var open in (bool[])[true, false])
        {
            Resize(window, open);
            Assert.Same(knob, Assert.Single(Shown<ToggleSwitch>(view)));
            Assert.Equal((true, 0), (knob.IsChecked, taps));
        }

        window.Close();
    });

    [Fact]
    public Task Usage_scrolled_down_does_not_jump_to_the_top_on_a_fold() => OnUi(Largest, () =>
    {
        var (window, view) = Open("10-usage", open: false);
        var list = Assert.Single(Shown<UsageView>(view)).GetVisualDescendants().OfType<ScrollViewer>().First();
        list.Offset = new Vector(0, list.Extent.Height - list.Viewport.Height);
        Settle();
        Assert.True(list.Offset.Y > 0, "the page does not scroll");

        foreach (var open in (bool[])[true, false])
        {
            Resize(window, open);
            Assert.True(list.Offset.Y > 0, "the page went back to the top");
        }

        window.Close();
    });

    [Fact]
    public Task The_move_to_list_of_a_card_stays_open_through_folds() => OnUi(1, () =>
    {
        var (window, view) = Open("6c-card", open: false);
        var moves = Assert.Single(Shown<Expander>(view), static e => Equals(e.Header, "Move to"));
        moves.IsExpanded = true;
        Settle();

        foreach (var open in (bool[])[true, false])
        {
            Resize(window, open);
            Assert.Same(moves, Assert.Single(Shown<Expander>(view), static e => Equals(e.Header, "Move to")));
            Assert.True(moves.IsExpanded);
        }

        window.Close();
    });

    // why: only that the menu that stays still works; where it stands after the words wrap anew is for a person to see
    [Fact]
    public Task The_copy_menu_open_during_a_fold_still_copies_the_word() => OnUiAsync(1, async () =>
    {
        var (window, _, words, at) = Words();
        Drag(window, at, []);
        Drag(window, at, []);
        var word = words.SelectedText;
        Assert.NotEmpty(word);

        Resize(window, open: true);

        var copy = Copy(window);
        Assert.True(new Rect(window.ClientSize).Contains(Area(copy, window)), $"Copy is at {Area(copy, window)}");
        await Press(copy);
        Assert.Equal(word, await window.Clipboard!.TryGetTextAsync());
        window.Close();
    });

    [Fact]
    public Task A_fold_while_locked_asks_for_Touch_ID_no_second_time() => OnUi(1, () =>
    {
        var asked = 0;
        var (window, view) = Holding(new LockViewModel("Touch ID", asks: true, _ =>
        {
            asked++;
            return Task.CompletedTask;
        }));
        var button = Assert.Single(Shown<Button>(view), static b => Equals(b.Content, "Unlock with Touch ID"));
        var before = asked;

        foreach (var open in (bool[])[true, false])
        {
            Resize(window, open);
            Assert.Same(button, Assert.Single(Shown<Button>(view), static b => Equals(b.Content, "Unlock with Touch ID")));
            Assert.Equal(before, asked);
            Assert.True(Seen(button, window).Height >= button.Bounds.Height - Edge, "the button is cut");
        }

        window.Close();
    });

    [Fact]
    public Task An_answer_half_typed_on_the_open_phone_keeps_focus_and_cursor_when_closed_with_the_keyboard_up() => OnUi(1, () =>
    {
        var (window, view) = Open("7b-needs-you-choices", open: true);
        foreach (var row in Shown<PickList>(view).SelectMany(static l => Shown<Button>(l)).ToList())
        {
            if (Shown<TextBox>(view).Any())
            {
                break;
            }

            row.Command!.Execute(row.CommandParameter);
            Settle();
        }

        var box = Shown<TextBox>(view).First();
        Assert.True(box.Focus());
        (box.Text, box.CaretIndex) = ("half an answer", 4);
        view.Fit(default, window.Height * Keyboard);
        Settle();

        Resize(window, open: false);
        Settle();

        var now = Assert.IsType<TextBox>(window.FocusManager!.GetFocusedElement());
        Assert.True(now.IsEffectivelyVisible);
        Assert.Equal(("half an answer", 4), (now.Text, now.CaretIndex));
        window.Close();
    });

    [Fact]
    public Task A_tab_switched_to_right_after_a_fold_is_laid_out_for_the_new_width() => OnUi(1, () =>
    {
        var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make("10-usage"));
        home.Tab = "Boards";
        var (window, view) = Holding(home);
        home.Tab = "Usage";
        Settle();

        (window.Width, window.Height) = (866, 669);
        home.Tab = "Boards";
        Settle();
        Settle();

        var board = Assert.Single(Shown<BoardsView>(view));
        Assert.True(((BoardsViewModel)board.DataContext!).Panes.IsSplit, "the board is still laid out for the closed phone");
        Assert.Empty(Shown<UsageView>(view));
        window.Close();
    });

    private static IEnumerable<T> Shown<T>(Control view)
        where T : Control => view.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible);

    // the closed phone with a screen that no fixture names
    private static (Window Window, PhoneView View) Holding(object screen)
    {
        var view = new PhoneView();
        view.Slot.Content = screen;
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Settle();
        return (window, view);
    }
}

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// The closed phone, when a note or a question leaves no room for the list or the chat under it (issue 6568): the page scrolls as a whole,
/// with the note or the question first and complete.
/// </summary>
[Trait("Lane", "integration")]
public sealed partial class LargestTextScrollTests
{
    private const double Largest = 53d / 17;
    private const double Edge = 0.5;
    private const double Reach = 44;

    // why: about what the keyboard takes of the phone's height
    private const double Keyboard = 0.4;

    // a wheel turns 50 points of a page at a time, and no page here is 100 turns long
    private const int Turns = 100;

    public static TheoryData<string, string> Pages => new()
    {
        { "6b-boards-refused", "This card changed" },
        { "7c-needs-you-not-sent", "The list moved" },
        { "9e-mate-asks", "The Mate is asking you something" },
        { "9j-mate-command", "Commands that start" },
        { "9b-mate-restart", "Restart the Mate?" },
        { "9q-mate-start-with-chat", "Start the Mate?" },
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public Task The_first_words_are_whole_and_the_rest_is_reached_by_scrolling(string fixture, string first) => OnUi(Largest, () =>
    {
        var (window, view) = Open(fixture, open: false);
        var words = First(view, first);
        // why: the layout leaves out a line that does not fit, and counts one more for the end of the text
        Assert.True(words.TextLayout.TextLines.Sum(static line => line.Length) >= words.Text!.Length, $"words are left out of '{words.Text}'");
        words.BringIntoView();
        Settle();
        var top = Area(words, window).Top;

        // why: BringIntoView stops at the first part that moved, so the page goes to its end first, as a finger takes it there
        var rest = Rest(view, fixture);
        var page = Page(List(view, fixture));
        page.Offset = new Vector(0, page.Extent.Height - page.Viewport.Height);
        Settle();
        rest.BringIntoView();
        Settle();

        var seen = Seen(rest, window);
        Assert.True(seen.Height >= Math.Min(Reach, rest.Bounds.Height) && Finds(window, seen.Center, rest), $"the rest shows {seen}");
        Assert.True(Seen(List(view, fixture), window).Height >= 2 * Reach, $"the list shows {Seen(List(view, fixture), window)}");

        page.Offset = default;
        Settle();
        Assert.Equal(top, Area(words, window).Top, 1.0);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Pages))]
    public Task A_finger_on_the_list_does_not_keep_the_page_from_going_back(string fixture, string first) => OnUi(Largest, () =>
    {
        var (window, view) = Open(fixture, open: false);
        var words = First(view, first);
        var list = List(view, fixture);
        var page = Page(list);
        var down = Seen(words, window).Center;
        Assert.True(Seen(words, window).Height > 0, "the first words do not show at the start");

        Turn(window, down, -1, () => page.Offset.Y >= page.Extent.Height - page.Viewport.Height - Edge);
        var shown = Seen(list, window);
        Assert.True(shown.Height >= 2 * Reach, $"at its end the page shows {shown} of the list");
        if (fixture.StartsWith('9'))
        {
            Assert.True(list.Offset.Y >= list.Extent.Height - list.Viewport.Height - 1, "the chat is not at its newest message");
            // why: while the Mate asks "are you sure" there is no box
            var send = view.GetVisualDescendants().OfType<Button>().SingleOrDefault(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Send", StringComparison.Ordinal));
            Assert.True(send is null || Seen(send, window).Height >= send.Bounds.Height - Edge, "at its end the page does not show the whole of Send");
        }

        Turn(window, shown.Center, 1, () => page.Offset.Y <= Edge);
        window.Close();
    });

    [Theory]
    [InlineData("6b-boards-refused", false)]
    [InlineData("6b-boards-refused", true)]
    [InlineData("7c-needs-you-not-sent", false)]
    [InlineData("7c-needs-you-not-sent", true)]
    public Task At_the_normal_size_the_note_stays_under_the_list(string fixture, bool open) => OnUi(1, () =>
    {
        var (window, view) = Open(fixture, open);
        var note = view.GetVisualDescendants().OfType<TapNoteView>().Single(static n => n.IsEffectivelyVisible);
        var list = List(view, fixture);

        Assert.True(Area(list, window).Bottom <= Area(note, window).Top + Edge, $"the list is at {Area(list, window)}, the note at {Area(note, window)}");
        Assert.DoesNotContain(list.GetVisualAncestors().OfType<ScrollViewer>(), static s => s.Extent.Height > s.Viewport.Height + Edge);
        window.Close();
    });

    [Theory]
    [InlineData("6b-boards-refused", "This card changed")]
    [InlineData("7c-needs-you-not-sent", "The list moved")]
    public Task A_closed_note_gives_the_list_its_page_back(string fixture, string first) => OnUi(Largest, () =>
    {
        var (window, view) = Open(fixture, open: false);
        var list = List(view, fixture);
        var words = First(view, first);
        var close = words.FindAncestorOfType<TapNoteView>()!.GetVisualDescendants().OfType<Button>().Single();

        close.Command!.Execute(parameter: null);
        Settle();

        var page = list.GetVisualAncestors().OfType<ScrollViewer>().LastOrDefault();
        Assert.True(page is null || (page.Offset.Y <= Edge && page.Extent.Height <= page.Viewport.Height + Edge), "the page still scrolls");
        Assert.True(Seen(list, window).Height >= list.Bounds.Height - Edge, "the list is cut");
        window.Close();
    });

    [Theory]
    [InlineData("6b-boards-refused", Largest)]
    [InlineData("7c-needs-you-not-sent", Largest)]
    [InlineData("6b-boards-refused", 1)]
    [InlineData("7c-needs-you-not-sent", 1)]
    public Task Closing_the_phone_brings_up_the_card_picked_far_down(string fixture, double text) => OnUi(text, () =>
    {
        var (window, view) = Open(fixture, open: true);
        // why: with a note up, the closed phone opens at the note
        Note(view).Close.Execute(parameter: null);
        Settle();
        var title = PickLast(view);

        Resize(window, open: false);

        var card = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && string.Equals(t.Text, title, StringComparison.Ordinal));
        var seen = Seen(card, window);
        Assert.True(seen.Height >= Math.Min(Reach, card.Bounds.Height), $"'{title}' shows {seen}");
        window.Close();
    });

    [Theory]
    [InlineData("6b-boards-refused", "This card changed", false)]
    [InlineData("6b-boards-refused", "This card changed", true)]
    [InlineData("7c-needs-you-not-sent", "The list moved", false)]
    [InlineData("7c-needs-you-not-sent", "The list moved", true)]
    // why: this page has several cards, so the one picked is far down the list
    [InlineData("7b-needs-you-choices", "The list moved", true)]
    public Task With_a_note_up_the_closed_phone_opens_at_the_note(string fixture, string first, bool picks) => OnUi(Largest, () =>
    {
        var (window, view) = Open(fixture, open: picks);
        Note(view).Text ??= "The list moved just as you tapped, so your answer wasn't sent. Tap again.";
        Settle();
        var picked = picks ? PickLast(view) : null;
        if (!picks)
        {
            Resize(window, open: true);
        }

        Resize(window, open: false);
        FrameFile.Save(window, $"phone-fold-{fixture}{(picks ? "-picked" : string.Empty)}");

        var page = view.GetVisualDescendants().OfType<PageScroll>().First(static s => s.IsEffectivelyVisible);
        var words = First(view, first);
        var seen = Seen(words, window);
        Assert.True(page.Offset.Y <= Edge && seen.Height >= Reach, string.Create(CultureInfo.InvariantCulture, $"the page is at {page.Offset.Y} of {page.Extent.Height - page.Viewport.Height}, the note shows {seen}"));
        if (picked is not null)
        {
            ClosingTheNoteShowsTheCardPicked(window, view, picked);
        }

        window.Close();
    });

    // the card picked on the open phone is still there under the note, and still the choice when the phone is opened again
    private static void ClosingTheNoteShowsTheCardPicked(Window window, PhoneView view, string title)
    {
        Note(view).Close.Execute(parameter: null);
        Settle();
        var card = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && string.Equals(t.Text, title, StringComparison.Ordinal));
        var seen = Seen(card, window);
        Assert.True(seen.Height >= Math.Min(Reach, card.Bounds.Height), $"'{title}' shows {seen} of {Area(card, window)}");

        Resize(window, open: true);
        var row = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && b.DataContext is ListRow { IsOn: true });
        Assert.Equal(title, ((ListRow)row.DataContext!).Title);
    }

    [Fact]
    public Task The_card_picked_stays_picked_over_a_fold_with_the_note_left_up() => OnUi(1.5, () =>
    {
        var (window, view) = Open("7b-needs-you-choices", open: true);
        Note(view).Text = "The list moved just as you tapped, so your answer wasn't sent. Tap again.";
        Settle();
        var title = PickLast(view);

        Resize(window, open: false);
        Resize(window, open: true);

        var row = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && b.DataContext is ListRow { IsOn: true });
        Assert.Equal(title, ((ListRow)row.DataContext!).Title);
        window.Close();
    });

    [Theory]
    [InlineData("6b-boards-refused")]
    [InlineData("7c-needs-you-not-sent")]
    public Task One_who_was_at_the_list_before_opening_the_phone_comes_back_to_it(string fixture) => OnUi(Largest, () =>
    {
        var (window, view) = Open(fixture, open: false);
        var page = Page(List(view, fixture));
        page.ScrollToEnd();
        Settle();

        Resize(window, open: true);
        Resize(window, open: false);

        Assert.True(page.Offset.Y >= page.Extent.Height - page.Viewport.Height - 1, string.Create(CultureInfo.InvariantCulture, $"the page is at {page.Offset.Y}"));
        Assert.True(Seen(List(view, fixture), window).Height >= 2 * Reach, $"the list shows {Seen(List(view, fixture), window)}");
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task A_box_typed_in_stays_in_sight_after_a_fold_with_a_note_up(double text) => OnUi(text, () =>
    {
        var (window, view) = Open("6c-card", open: false);
        Note(view).Text = "This card changed since the board was read. Look at it again, then move it.";
        Settle();
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);
        box.BringIntoView();
        Settle();
        Assert.True(box.Focus(), "the box did not take the focus");
        Settle();

        Resize(window, open: true);
        Resize(window, open: false);

        var seen = Seen(box, window);
        Assert.True(box.IsFocused && seen.Height >= Math.Min(Reach, box.Bounds.Height), $"the box shows {seen} of {Area(box, window)}, focused {box.IsFocused}");
        window.Close();
    });

    private static TapNote Note(PhoneView view) =>
        (TapNote)view.GetVisualDescendants().OfType<TapNoteView>().Single(static n => n.DataContext is TapNote && n.IsEffectivelyVisible).DataContext!;

    // the last row of the open phone's list, and its title
    private static string PickLast(PhoneView view)
    {
        var last = view.GetVisualDescendants().OfType<Button>().Last(static b => b.IsEffectivelyVisible && b.DataContext is ListRow);
        var title = ((ListRow)last.DataContext!).Title;
        last.Command!.Execute(last.CommandParameter);
        Settle();
        return title;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_box_is_where_it_was_after_the_page_stopped_scrolling_for_a_while(bool fold) => OnUi(Largest, () =>
    {
        var (window, view) = Open("9j-mate-command", open: false);
        var page = Page(List(view, "9j-mate-command"));
        page.ScrollToEnd();
        Settle();
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);

        if (fold)
        {
            Resize(window, open: true);
            Resize(window, open: false);
        }
        else
        {
            Assert.True(box.Focus(), "the box did not take the focus");
            Settle();
            _ = window.FocusManager!.Focus(element: null);
            Settle();
        }

        var seen = Seen(box, window);
        Assert.True(seen.Height >= Math.Min(Reach, box.Bounds.Height), $"the box shows {seen}");
        window.Close();
    });

    [Fact]
    public Task Restart_asked_over_the_Mates_question_keeps_a_way_back_to_it() => OnUi(Largest, () =>
    {
        var (window, view) = Open("9e-mate-asks", open: false);
        var restart = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Restart", StringComparison.Ordinal));

        restart.Command!.Execute(restart.CommandParameter);
        Settle();

        var chat = List(view, "9e-mate-asks");
        var page = chat.GetVisualAncestors().OfType<ScrollViewer>().First();
        Assert.True(chat.Bounds.Height <= page.Viewport.Height - Reach + Edge, string.Create(CultureInfo.InvariantCulture, $"the talk is {chat.Bounds.Height} high in a page of {page.Viewport.Height}"));
        window.Close();
    });

    [Theory]
    [InlineData("6b-boards-refused", "This card changed")]
    [InlineData("7c-needs-you-not-sent", "The list moved")]
    public Task A_note_that_comes_after_a_fold_starts_at_the_top(string fixture, string first) => OnUi(Largest, () =>
    {
        var (window, view) = Open(fixture, open: false);
        var note = (TapNote)view.GetVisualDescendants().OfType<TapNoteView>().Single(static n => n.IsEffectivelyVisible).DataContext!;
        var said = note.Text;
        note.Text = null;
        Settle();
        Resize(window, open: true);
        Resize(window, open: false);

        note.Text = said;
        Settle();
        Settle();

        var page = Page(List(view, fixture));
        Assert.Equal(0, page.Offset.Y, 1.0);
        Assert.True(Seen(First(view, first), window).Height >= Reach, "the note does not start the page");
        window.Close();
    });

    [Theory]
    [InlineData("6b-boards-refused")]
    [InlineData("7c-needs-you-not-sent")]
    public Task The_next_note_starts_at_the_top_after_one_that_went_while_scrolled_down(string fixture) => OnUi(Largest, () =>
    {
        var (window, view) = Open(fixture, open: false);
        var note = (TapNote)view.GetVisualDescendants().OfType<TapNoteView>().Single(static n => n.IsEffectivelyVisible).DataContext!;
        var said = note.Text;
        var page = Page(List(view, fixture));
        page.ScrollToEnd();
        Settle();

        note.Text = null;
        Settle();
        note.Text = said;
        Settle();
        Settle();

        Assert.Equal(0, Page(List(view, fixture)).Offset.Y, 1.0);
        window.Close();
    });

    [Fact]
    public Task Restart_asked_again_starts_at_the_top() => OnUi(Largest, () =>
    {
        var (window, view) = Open("9e-mate-asks", open: false);
        Tap(view, "Restart");
        var page = view.GetVisualDescendants().OfType<PageScroll>().First(static s => s.IsEffectivelyVisible && s.Extent.Height > s.Viewport.Height + Edge);
        page.ScrollToEnd();
        Settle();

        var tab = view.GetVisualDescendants().OfType<PhoneMateView>().Single(static v => v.IsEffectivelyVisible);
        ((MateTab)tab.DataContext!).Mate.Keep.Execute(parameter: null);
        Settle();
        Tap(view, "Restart");
        Settle();

        Assert.Equal(0, page.Offset.Y, 1.0);
        window.Close();
    });

    private static void Tap(PhoneView view, string label)
    {
        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, label, StringComparison.Ordinal));
        button.Command!.Execute(button.CommandParameter);
        Settle();
    }

    [Theory]
    [InlineData(1.5, false)]
    [InlineData(1.75, false)]
    [InlineData(2.0, false)]
    [InlineData(1.5, true)]
    [InlineData(2.0, true)]
    public Task The_answer_box_shows_when_the_keyboard_makes_a_page_with_a_note_long(double size, bool open) => OnUi(size, () =>
    {
        var (window, view) = Open("7b-needs-you-choices", open);

        // why: the open phone shows one card beside the list, and the one with a box may be another
        foreach (var row in view.GetVisualDescendants().OfType<PickList>().SelectMany(static l => l.GetVisualDescendants().OfType<Button>()).ToList())
        {
            if (view.GetVisualDescendants().OfType<TextBox>().Any(static b => b.IsEffectivelyVisible))
            {
                break;
            }

            row.Command!.Execute(row.CommandParameter);
            Settle();
        }

        var note = (TapNote)view.GetVisualDescendants().OfType<TapNoteView>().Single(static n => n.IsVisible).DataContext!;
        note.Text = "The list moved just as you tapped, so your answer wasn't sent. Tap again.";
        Settle();
        var box = view.GetVisualDescendants().OfType<TextBox>().First(static b => b.IsEffectivelyVisible);
        box.BringIntoView();
        Settle();

        Assert.True(box.Focus(), "the box did not take the focus");
        view.Fit(default, view.Bounds.Height * Keyboard);
        Settle();
        Settle();

        var seen = Seen(box, window);
        Assert.True(seen.Height >= Math.Min(Reach, box.Bounds.Height) && seen.Bottom <= (window.Height * (1 - Keyboard)) + Edge, $"the box shows {seen} of {Area(box, window)}");
        window.Close();
    });

    private static void Resize(Window window, bool open)
    {
        (window.Width, window.Height) = open ? (866.0, 669.0) : (381.0, 678.0);
        Settle();
        Settle();
    }

    private static TextBlock First(PhoneView view, string words) => view.GetVisualDescendants().OfType<TextBlock>()
        .First(t => t.IsEffectivelyVisible && t.Text?.Contains(words, StringComparison.Ordinal) == true);

    // what scrolls the cards, or the chat
    private static ScrollViewer List(PhoneView view, string fixture)
    {
        var all = view.GetVisualDescendants().OfType<ScrollViewer>().Where(static s => s.IsEffectivelyVisible);
        return fixture.StartsWith('9')
            ? all.Single(static s => string.Equals(s.Name, "Scroll", StringComparison.Ordinal))
            : all.First(static s => s.GetVisualDescendants().OfType<PickList>().Any() && s.TemplatedParent is null && !s.GetVisualDescendants().OfType<TapNoteView>().Any());
    }

    // the first card, or the newest message
    private static Control Rest(PhoneView view, string fixture)
    {
        var inside = List(view, fixture).GetVisualDescendants().OfType<Control>().Where(static c => c.IsEffectivelyVisible && c.Bounds.Height > 0);
        // why: a finger between two words meets the message's bubble, not its text
        return fixture.StartsWith('9') ? inside.OfType<SelectableTextBlock>().Last().GetVisualAncestors().OfType<Border>().First() : inside.OfType<Button>().First();
    }

    private static ScrollViewer Page(Control inside)
    {
        var page = inside.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault(static s => s.Extent.Height > s.Viewport.Height + Edge);
        Assert.True(page is not null, "nothing scrolls the page as a whole");
        return page;
    }

    private static void Turn(Window window, Point at, double way, Func<bool> done)
    {
        for (var turn = 0; !done(); turn++)
        {
            Assert.True(turn < Turns, $"the page did not move to its {(way < 0 ? "end" : "start")} in {Turns} turns of the wheel at {at}");
            window.MouseWheel(at, new Vector(0, way));
            Settle();
        }
    }

    private static bool Finds(Window window, Point at, Control control) =>
        window.InputHitTest(at) is Visual hit && (hit == control || control.IsVisualAncestorOf(hit));

    private static Rect Seen(Control control, Window window)
    {
        var seen = Area(control, window).Intersect(new Rect(window.ClientSize));
        foreach (var above in control.GetVisualAncestors().OfType<Control>().Where(static a => a.ClipToBounds))
        {
            seen = seen.Intersect(Area(above, window));
        }

        return seen;
    }

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static (Window Window, PhoneView View) Open(string fixture, bool open)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var (width, height) = open ? (866.0, 669.0) : (381.0, 678.0);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Settle();
        return (window, view);
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LargestTextScrollTests).Assembly).Dispatch(
        () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
            try
            {
                body();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);
}

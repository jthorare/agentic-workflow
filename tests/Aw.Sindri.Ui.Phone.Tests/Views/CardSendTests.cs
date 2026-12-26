using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The button that sends a message box's text stays whole above the keyboard, and the box's scroll bar lies on no letter (issue 6844).</summary>
[Trait("Lane", "integration")]
public sealed class CardSendTests
{
    private const double Open = 866;
    private const double Closed = 381;
    private const double Largest = 53d / 17;

    // the share of the closed phone's height that the keyboard took in the simulator: 304 of 678 points
    private const double Keys = 0.45;

    private static readonly string _draft = string.Join(
        ' ', Enumerable.Range(1, 30).Select(static n => string.Create(CultureInfo.InvariantCulture, $"Sentence {n} of the draft.")));

    public static MatrixTheoryData<string, double, double> Cases => new(
        ["6c-card|Reply to the agent|Send", "7b-needs-you-choices||Send answer"], [Closed, Open], [1, 1.5, Largest]);

    public static MatrixTheoryData<string, double> Boxes => new(
        ["6c-card|Reply to the agent|Send", "7b-needs-you-choices||Send answer", "9-mate|Message Mate|Send"], [1, 1.5, Largest]);

    [Theory]
    [MemberData(nameof(Cases))]
    public Task Send_is_above_the_keyboard_with_the_cursor(string page, double width, double text) => OnUi(text, () =>
    {
        var (window, box, send) = Shown(page, width);
        Raise(window);
        AssertInView(window, box, send, "as the keyboard came");

        box.Text = _draft + "\none more line";
        box.CaretIndex = box.Text.Length;
        Dispatcher.UIThread.RunJobs();
        AssertInView(window, box, send, "with a line added");

        foreach (var (next, pose) in new[] { (width < Open ? Open : Closed, "folded"), (width, "folded back") })
        {
            Size(window, next);

            // why: Needs You builds its card again after a fold, and the person taps the box again
            (box, send) = Typing(window, page);
            Raise(window);
            AssertInView(window, box, send, pose);
        }

        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task A_page_scrolled_by_hand_is_not_pulled_back_until_typing(double text) => OnUi(text, () =>
    {
        var (window, box, send) = Shown("6c-card|Reply to the agent|Send", Closed);
        Raise(window);
        var page = box.GetVisualAncestors().OfType<ScrollViewer>().First();
        page.Offset = default;
        Dispatcher.UIThread.RunJobs();

        // the phone reports its edges and keyboard again, unchanged and with nothing typed: the page stays where the person put it
        Raise(window);
        Assert.Equal(0, page.Offset.Y);

        box.Text = _draft + " x";
        Dispatcher.UIThread.RunJobs();
        AssertInView(window, box, send, "typed again");
        window.Close();
    });

    [Theory]
    [InlineData("6c-card|Reply to the agent|Send")]
    [InlineData("7b-needs-you-choices||Send answer")]
    public Task The_box_has_its_own_height_again_without_the_keyboard(string page) => OnUi(Largest, () =>
    {
        var (window, box, _) = Shown(page, Closed);
        var own = box.MaxHeight;
        Raise(window);
        Assert.True(box.MaxHeight < own, "with the keyboard up the box is lower");
        ((PhoneView)window.Content!).Fit(default, 0);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(own, box.MaxHeight);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Boxes))]
    public Task No_letter_lies_under_the_scroll_bar(string page, double text) => OnUi(text, () =>
    {
        var (window, box, _) = Shown(page, Closed);
        var bar = box.GetVisualDescendants().OfType<ScrollBar>().Single(static b => b.Orientation == Orientation.Vertical);
        var words = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        Assert.True(bar.IsEffectivelyVisible, "the draft is longer than the box, so the bar shows");

        var right = words.TranslatePoint(new Point(words.Bounds.Width, 0), box)!.Value.X;
        var left = bar.TranslatePoint(default, box)!.Value.X;
        Assert.True(right <= left + 0.5, string.Create(CultureInfo.InvariantCulture, $"the text ends at {right:0.#}, and the bar starts at {left:0.#}"));
        window.Close();
    });

    // why: opened after the closed phone showed it, so that Needs You has its card beside the list too
    [Fact]
    public Task A_one_line_box_keeps_its_whole_width() => OnUi(1, () =>
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("2-add-computer");
        var window = new Window { Width = Closed, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<TextBox>().First(static b => b.IsEffectivelyVisible);
        var scroll = box.GetVisualDescendants().OfType<ScrollViewer>().Single();
        var words = box.GetVisualDescendants().OfType<TextPresenter>().Single();

        Assert.Equal(scroll.Bounds.Width, words.Bounds.Width, 0.5);
        window.Close();
    });

    private static (Window Window, TextBox Box, Button Send) Shown(string page, double width)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(page.Split('|')[0]);
        var window = new Window { Width = Closed, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Size(window, width);
        var (box, send) = Typing(window, page);
        return (window, box, send);
    }

    private static (TextBox Box, Button Send) Typing(Window window, string page)
    {
        var parts = page.Split('|');

        // why: the open phone shows a question's box only once its row is picked, and not every question takes words
        foreach (var row in window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("row")).ToList())
        {
            if (window.GetVisualDescendants().OfType<TextBox>().Any(static b => b.IsEffectivelyVisible))
            {
                break;
            }

            row.Command!.Execute(row.CommandParameter);
            Dispatcher.UIThread.RunJobs();
        }

        var box = window.GetVisualDescendants().OfType<TextBox>().First(b => b.IsEffectivelyVisible
            && (parts[1].Length == 0 || string.Equals(AutomationProperties.GetName(b), parts[1], StringComparison.Ordinal)));
        Assert.True(box.Focus());
        if (!(box.Text ?? string.Empty).StartsWith(_draft, StringComparison.Ordinal))
        {
            box.Text = _draft;
        }

        box.CaretIndex = box.Text!.Length;
        Dispatcher.UIThread.RunJobs();
        var send = box.GetVisualAncestors().OfType<Control>().SelectMany(static a => a.GetVisualChildren().OfType<Button>())
            .First(b => string.Equals(b.Content as string, parts[2], StringComparison.Ordinal));
        return (box, send);
    }

    private static void Size(Window window, double width)
    {
        (window.Width, window.Height) = (width, width < 700 ? 678 : 669);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Raise(Window window)
    {
        ((PhoneView)window.Content!).Fit(default, window.Height * Keys);
        Dispatcher.UIThread.RunJobs();
    }

    // Send whole, and the cursor's line, inside the page's scroll viewer and above the keyboard.
    private static void AssertInView(Window window, TextBox box, Button send, string pose)
    {
        var page = box.GetVisualAncestors().OfType<ScrollViewer>().First();
        var (top, edge) = (page.TranslatePoint(default, window)!.Value.Y, window.Height * (1 - Keys));
        var (from, to) = (send.TranslatePoint(default, window)!.Value.Y, send.TranslatePoint(new Point(0, send.Bounds.Height), window)!.Value.Y);
        var words = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        var scroll = box.GetVisualDescendants().OfType<ScrollViewer>().Single();
        var caret = words.TextLayout.HitTestTextPosition(box.CaretIndex);
        var inBox = words.TranslatePoint(caret.TopLeft, scroll)!.Value.Y;
        var (head, foot) = (words.TranslatePoint(caret.TopLeft, window)!.Value.Y, words.TranslatePoint(caret.BottomLeft, window)!.Value.Y);
        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"{pose}: page {top:0} to keyboard {edge:0}, cursor {head:0}-{foot:0}, box {box.Bounds.Height:0} shows {scroll.Bounds.Height:0}, Send {from:0}-{to:0}");
        TestContext.Current.TestOutputHelper?.WriteLine(seen);
        Assert.True(to <= edge + 0.5 && from >= top - 0.5, seen);
        Assert.True(head >= top - 0.5 && foot <= edge + 0.5 && inBox >= -0.5 && inBox + caret.Height <= scroll.Bounds.Height + 0.5, seen);
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CardSendTests).Assembly).Dispatch(
        () =>
        {
            // why: the session's app is PhoneApp, set by TestAppBuilder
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

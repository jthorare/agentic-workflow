using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Folding the phone rewraps a long draft, and the cursor stays in view (issue 6247). Every message box of the phone takes this from its style.</summary>
[Trait("Lane", "integration")]
public sealed class DraftCaretTests
{
    private const double Open = 866;
    private const double Closed = 381;

    private static readonly string _draft = string.Join(
        ' ', Enumerable.Range(1, 60).Select(static n => string.Create(CultureInfo.InvariantCulture, $"Sentence {n} of the draft.")));

    public static MatrixTheoryData<string, string, bool, double> Cases => new(["9-mate|Message Mate", "6c-card|Reply to the agent"], ["end", "middle"], [false, true], [1, 1.5]);

    [Theory]
    [MemberData(nameof(Cases))]
    public Task The_cursor_stays_in_view_closing_and_opening(string page, string at, bool keyboard, double text) => OnUi(text, () =>
    {
        var (window, box) = Shown(page, keyboard);
        var caret = string.Equals(at, "end", StringComparison.Ordinal) ? _draft.Length : _draft.Length / 2;
        box.CaretIndex = caret;
        (box.SelectionStart, box.SelectionEnd) = (caret - 5, caret);
        Dispatcher.UIThread.RunJobs();
        AssertCaretInView(box, "open at first");

        foreach (var (width, pose) in new[] { (Closed, "closed"), (Open, "open again") })
        {
            Fold(window, width);
            AssertCaretInView(box, pose);
            Assert.Equal((_draft, caret, caret - 5, caret), (box.Text, box.CaretIndex, box.SelectionStart, box.SelectionEnd));
        }

        window.Close();
    });

    // why: only a fold may move what a person scrolled to; a keyboard changes the height alone
    [Fact]
    public Task A_draft_scrolled_by_hand_stays_until_the_next_fold() => OnUi(1, () =>
    {
        var (window, box) = Shown("9-mate|Message Mate", keyboard: false);
        box.CaretIndex = _draft.Length;
        Dispatcher.UIThread.RunJobs();
        Fold(window, Closed);
        var scroll = Scroll(box);
        scroll.Offset = default;
        Dispatcher.UIThread.RunJobs();

        ((PhoneView)window.Content!).Fit(default, window.Height * 0.4);
        window.Height -= 40;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, scroll.Offset.Y);

        Fold(window, Open);
        AssertCaretInView(box, "open again");
        window.Close();
    });

    private static (Window Window, TextBox Box) Shown(string page, bool keyboard)
    {
        var (fixture, name) = (page.Split('|')[0], page.Split('|')[1]);
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = Open, Height = 669, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));
        Assert.True(box.Focus());
        if (keyboard)
        {
            view.Fit(default, window.Height * 0.4);
        }

        box.Text = _draft;
        Dispatcher.UIThread.RunJobs();
        return (window, box);
    }

    private static void Fold(Window window, double width)
    {
        (window.Width, window.Height) = (width, width < 700 ? 678 : 669);
        Dispatcher.UIThread.RunJobs();
    }

    private static ScrollViewer Scroll(TextBox box) => box.GetVisualDescendants().OfType<ScrollViewer>().Single();

    private static void AssertCaretInView(TextBox box, string pose)
    {
        var (scroll, text) = (Scroll(box), box.GetVisualDescendants().OfType<TextPresenter>().Single());
        var caret = text.TextLayout.HitTestTextPosition(box.CaretIndex);
        var top = text.TranslatePoint(caret.TopLeft, scroll)!.Value.Y;
        Assert.True(
            top >= -0.5 && top + caret.Height <= scroll.Bounds.Height + 0.5,
            string.Create(CultureInfo.InvariantCulture, $"{pose}: the cursor is at {top:0} to {top + caret.Height:0} of a box that shows 0 to {scroll.Bounds.Height:0}"));
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(DraftCaretTests).Assembly).Dispatch(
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

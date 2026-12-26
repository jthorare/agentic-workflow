using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A box that was made lower for its button gets its height back, and so do the open phone's pills (issue 6844).</summary>
[Trait("Lane", "integration")]
public sealed class CardSendRoomTests
{
    private const double Largest = 53d / 17;
    private const double Keys = 304;

    // higher than the whole page, so that the box would be lowered even with the keyboard gone
    private const double Own = 800;

    private static readonly string _draft = string.Join(
        ' ', Enumerable.Range(1, 30).Select(static n => string.Create(CultureInfo.InvariantCulture, $"Sentence {n} of the draft.")));

    [Fact]
    public Task A_keyboard_that_closes_before_the_posted_work_runs_leaves_the_box_its_height() => OnUi(1, () =>
    {
        var (window, view, box, _, _) = Page();

        view.Fit(default, Keys);
        view.Fit(default, 0);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Own, box.MaxHeight);
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_lowered_box_gets_its_height_back_when_the_focus_is_elsewhere(bool toBox) => OnUi(1, () =>
    {
        var (window, view, box, other, button) = Page();
        view.Fit(default, Keys);
        Dispatcher.UIThread.RunJobs();
        Assert.True(box.MaxHeight < Own, "with the keyboard up the box is lower");

        if (toBox)
        {
            Assert.True(other.Focus());
            other.Text = "Yes.";
        }
        else
        {
            Assert.True(button.Focus());
            view.Fit(default, Keys + 1);
        }

        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Own, box.MaxHeight);
        window.Close();
    });

    [Theory]
    [InlineData(1, true)]
    [InlineData(Largest, false)]
    public Task The_open_phones_pills_hide_only_while_typing_at_large_text(double text, bool shown) => OnUi(text, () =>
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("6c-card");
        var window = new Window { Width = 866, Height = 669, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var pills = window.GetVisualDescendants().OfType<Panel>().Single(static p => string.Equals(p.Name, "SplitPills", StringComparison.Ordinal));
        Assert.True(pills.IsEffectivelyVisible, "before typing");

        Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus());
        view.Fit(default, Keys);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(shown, pills.IsEffectivelyVisible);

        view.Fit(default, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.True(pills.IsEffectivelyVisible, "after the keyboard closed");
        window.Close();
    });

    // A page of its own: a box with its button, a box that keeps nothing with it, and a button elsewhere.
    private static (Window Window, PhoneView View, TextBox Box, TextBox Other, Button Button) Page()
    {
        var box = new TextBox { Text = _draft, TextWrapping = TextWrapping.Wrap, MaxHeight = Own, Classes = { "phone" } };
        var other = new TextBox { MaxHeight = 100, Classes = { "phone" } };
        var button = new Button { Content = "Elsewhere" };
        var keep = new StackPanel { Classes = { "keep" }, Children = { box, new Button { Content = "Send", MinHeight = 48 } } };
        var view = new PhoneView();
        view.Slot.Content = new ScrollViewer { Content = new StackPanel { Children = { keep, other, button } } };
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(box.Focus());
        Dispatcher.UIThread.RunJobs();
        return (window, view, box, other, button);
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CardSendRoomTests).Assembly).Dispatch(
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

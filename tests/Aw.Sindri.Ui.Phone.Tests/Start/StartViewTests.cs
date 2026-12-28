using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Start;

/// <summary>The form on the Duo: Start stays where a thumb finds it while the keyboard is up, and is off while the computer is away.</summary>
[Trait("Lane", "integration")]
public sealed class StartViewTests
{
    private const double Largest = 53d / 17;

    [Theory]
    [InlineData(381, 678, 1)]
    [InlineData(381, 678, 1.5)]
    [InlineData(381, 678, Largest)]
    [InlineData(866, 669, 1)]
    [InlineData(866, 669, Largest)]
    public Task Start_stays_above_the_keyboard(double width, double height, double text) => AboveKeyboard("9-start", width, height, text);

    [Theory]
    [InlineData(381, 678, Largest)]
    [InlineData(866, 669, Largest)]
    public Task Start_stays_above_the_keyboard_under_a_status_line(double width, double height, double text) =>
        AboveKeyboard("9g-start-not-sure", width, height, text);

    private static Task AboveKeyboard(string screen, double width, double height, double text) => OnUi(() =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var (window, view, _) = Open(screen, width, height);
            var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);
            Assert.True(box.Focus());
            view.Fit(default, height * 0.4);
            Dispatcher.UIThread.RunJobs();

            var button = StartButton(view);
            var top = button.TranslatePoint(default, window)!.Value.Y;
            Assert.True(button.Bounds.Height >= 44);
            Assert.True(top >= 0 && top + button.Bounds.Height <= height * 0.6, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Start is at {top} to {top + button.Bounds.Height}"));
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Fact]
    public Task While_the_computer_is_away_Start_is_off_and_the_text_stays() => OnUi(() =>
    {
        var (window, view, home) = Open("9-start", 381, 678);
        var form = Assert.IsType<StartViewModel>(home.Sheet!.Model);
        var typed = form.Prompt;
        Assert.True(StartButton(view).IsEffectivelyEnabled);

        home.Follow(LinkState.Reconnecting(1));
        Dispatcher.UIThread.RunJobs();

        Assert.False(StartButton(view).IsEffectivelyEnabled);
        home.Follow(LinkState.Connected(5000));
        Dispatcher.UIThread.RunJobs();

        // why: the banner and the greying are the frame's; the form's part is that it is still the same one, with the text in its box
        Assert.Same(form, home.Sheet!.Model);
        Assert.Equal(typed, view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Text);
        Assert.True(StartButton(view).IsEffectivelyEnabled);
        window.Close();
    });

    [Fact]
    public Task A_new_status_line_is_brought_into_view() => OnUi(() =>
    {
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, Largest);
        try
        {
            var (window, view, home) = Open("9-start", 381, 678);
            view.Fit(default, 678 * 0.4);
            Dispatcher.UIThread.RunJobs();
            var page = view.GetVisualDescendants().OfType<ScrollViewer>().First(static s => s.GetVisualParent() is DockPanel && s.FindAncestorOfType<StartView>() is not null);
            page.ScrollToEnd();
            Dispatcher.UIThread.RunJobs();
            Assert.True(page.Offset.Y > 0);

            Assert.IsType<StartViewModel>(home.Sheet!.Model).Go.Execute(parameter: null);
            Dispatcher.UIThread.RunJobs();

            var line = view.GetVisualDescendants().OfType<TextBlock>().Single(static t => string.Equals(t.Name, "StatusLine", StringComparison.Ordinal));
            var top = line.TranslatePoint(default, page)!.Value.Y;
            Assert.True(top >= -0.5 && top < page.Viewport.Height, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the line is at {top} of {page.Viewport.Height}"));
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    private static Button StartButton(PhoneView view) => view.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "StartButton", StringComparison.Ordinal));

    private static (Window Window, PhoneView View, HomeViewModel Home) Open(string screen, double width, double height)
    {
        var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make(screen));
        var view = new PhoneView();
        view.Slot.Content = home;
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view, home);
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(StartViewTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}

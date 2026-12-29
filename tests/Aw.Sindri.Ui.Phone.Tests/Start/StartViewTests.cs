using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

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
            if (text < Largest)
            {
                Assert.Null(button.FindAncestorOfType<ScrollViewer>());   // docked: no scroll away at these sizes
            }

            button.BringIntoView();   // at the largest text it may stand at the end of the page
            Dispatcher.UIThread.RunJobs();
            var top = button.TranslatePoint(default, window)!.Value.Y;
            Assert.True(button.Bounds.Height >= 44);
            Assert.True(top >= 0 && top + button.Bounds.Height <= Math.Ceiling(height * 0.6), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Start is at {top} to {top + button.Bounds.Height}"));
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
        var cross = view.GetVisualDescendants().OfType<BackFace>().Single(static f => f.IsEffectivelyVisible).FindAncestorOfType<Button>()!;
        Assert.True(cross.IsEffectivelyEnabled);   // the way out needs no computer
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

    [Theory]
    [InlineData(381, 678)]
    [InlineData(669, 866)]
    [InlineData(866, 669)]
    public Task With_the_largest_text_and_the_keyboard_the_page_keeps_two_lines_and_Start_is_reached(double width, double height) => OnUi(() =>
    {
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, Largest);
        try
        {
            var (window, view, _) = Open("9-start", width, height);
            var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);
            Assert.True(box.Focus());
            view.Fit(default, height * 0.4);
            Dispatcher.UIThread.RunJobs();
            var page = view.GetVisualDescendants().OfType<ScrollViewer>().First(static s => s.GetVisualParent() is DockPanel && s.FindAncestorOfType<StartView>() is not null);
            var root = (Control)page.GetVisualParent()!;
            Assert.True(
                page.Viewport.Height >= 2 * 1.2 * box.FontSize,
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the page is {page.Viewport.Height} of {root.Bounds.Height}, the text {box.FontSize}"));
            Save(window, "typing", width);

            var button = StartButton(view);
            button.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            var top = button.TranslatePoint(default, window)!.Value.Y;
            Assert.True(top >= 0 && top + button.Bounds.Height <= Math.Ceiling(height * 0.6), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Start is at {top} to {top + button.Bounds.Height}"));
            Save(window, "typing-at-start", width);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Fact]
    public Task When_the_keyboard_closes_Start_stands_under_the_page_again() => OnUi(() => WithLargestText(() =>
    {
        var (window, view, _) = Open("9-start", 381, 678);
        view.Fit(default, 678 * 0.4);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(StartButton(view).FindAncestorOfType<ScrollViewer>());

        view.Fit(default, 0);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(StartButton(view).FindAncestorOfType<ScrollViewer>());
        var line = view.GetVisualDescendants().OfType<TextBlock>().Single(static t => string.Equals(t.Name, "WhereLine", StringComparison.Ordinal));
        Assert.NotNull(line.FindAncestorOfType<ScrollViewer>());   // at the largest text the line is read in the form
        window.Close();
    }));

    [Fact]
    public Task A_tap_on_Start_while_the_keyboard_closes_never_sends_twice() => OnUi(() => WithLargestText(() =>
    {
        List<StartAgentRequest> sent = [];
        var (window, view, _) = Open("9-start", 381, 678);
        view.GetVisualDescendants().OfType<StartView>().Single().DataContext = Counting(sent);
        view.Fit(default, 678 * 0.4);
        Dispatcher.UIThread.RunJobs();
        var button = StartButton(view);
        button.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var finger = Middle(button, window);

        // the finger goes down with the keyboard up, the keyboard closes, the finger lifts where it was
        window.MouseDown(finger, MouseButton.Left);
        view.Fit(default, 0);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(finger, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(sent.Count, 0, 1);

        // a second tap, where Start stands now: one send in all, whether the first tap counted or not
        var again = Middle(button, window);
        window.MouseDown(again, MouseButton.Left);
        window.MouseUp(again, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        _ = Assert.Single(sent);

        // and one more, with the answer still out
        var more = Middle(button, window);
        window.MouseDown(more, MouseButton.Left);
        window.MouseUp(more, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        _ = Assert.Single(sent);
        window.Close();
    }));

    [Theory]
    [InlineData(381, 678)]
    [InlineData(669, 866)]
    public Task The_cross_starts_with_the_cards_and_the_switch_ends_with_the_arrows(double width, double height) => OnUi(() =>
    {
        var (window, view, _) = Open("9-start", width, height);
        var card = view.GetVisualDescendants().OfType<Border>().First(static b => b.IsEffectivelyVisible && b.Classes.Contains("phone-card"));
        var cross = view.GetVisualDescendants().OfType<BackFace>().Single(static f => f.IsEffectivelyVisible).FindAncestorOfType<Button>()!;
        // where the cards start on the closed phone: a wide screen centres them in a column, and the sheet's head keeps the page's margin
        Assert.Equal(16, cross.TranslatePoint(default, window)!.Value.X, 1.0);
        if (width < 600)
        {
            Assert.Equal(16, card.TranslatePoint(default, window)!.Value.X, 1.0);
        }

        var arrow = card.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().First(static p => p.Classes.Contains("chevron"));
        var track = card.GetVisualDescendants().OfType<Border>().Single(static b => string.Equals(b.Name, "OuterBorder", StringComparison.Ordinal) && b.FindAncestorOfType<ToggleSwitch>() is not null);
        Assert.Equal(Right(arrow, window), Right(track, window), 1.5);
        window.Close();
    });

    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task At_the_largest_text_the_title_is_whole_and_a_short_repo_name_is_one_line(double width, double height) => OnUi(() => WithLargestText(() =>
    {
        var (window, view, _) = Open("9-start", width, height);
        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).ToList();

        var title = texts.Single(static t => string.Equals(t.Text, "New agent", StringComparison.Ordinal) && t.Classes.Contains("closes"));
        var wide = TitleText.WidthOf("New agent", new Typeface(title.FontFamily, title.FontStyle, title.FontWeight), title.FontSize);
        Assert.True(wide <= title.Bounds.Width + 0.5, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the title needs {wide} and has {title.Bounds.Width}"));
        _ = Assert.Single(texts.Single(static t => string.Equals(t.Text, "shop-api", StringComparison.Ordinal)).TextLayout.TextLines);
        window.Close();
    }));

    private static double Right(Control control, Window window) => control.TranslatePoint(new Point(control.Bounds.Width, 0), window)!.Value.X;

    private static void Save(Window window, string name, double width) =>
        FrameFile.Save(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"phone-largest-{name}-9-start-{width}"));

    private static void WithLargestText(Action body)
    {
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, Largest);
        try
        {
            body();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    }

    private static Point Middle(Control control, Window window) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    // a form whose sends are counted and never answered
    private static StartViewModel Counting(List<StartAgentRequest> sent)
    {
        var never = new TaskCompletionSource<Result<AgentStartedView>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var choices = new AgentLastStartView("api", "codex", [new("api", Onboarded: true)], [new("codex", "Codex", Installed: true, SignedIn: true)]);
        var form = new StartViewModel(new StartPorts(
            "studio-mac",
            _ => Task.FromResult<Result<AgentLastStartView>>(choices),
            request =>
            {
                sent.Add(request);
                return never.Task;
            },
            static () => "actid0001",
            KeptPrompt.InMemory(),
            static () => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task,
            TimeProvider.System,
            static (_, _) => { }));
        form.Reload.Execute(parameter: null);
        return form;
    }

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

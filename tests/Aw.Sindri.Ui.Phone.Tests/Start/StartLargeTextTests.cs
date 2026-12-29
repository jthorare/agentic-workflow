using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Start;

/// <summary>
/// The start form and the computer form at the largest text on the Duo, closed with its status column and open, with the keyboard up.
/// </summary>
[Trait("Lane", "integration")]
public sealed partial class StartLargeTextTests
{
    private const double Largest = 53d / 17;
    // why: the closed phone's keyboard as the simulator showed it, 304 of 678 points; the open one's is not measured yet
    private const int ClosedKeyboard = 304;
    private const int OpenKeyboard = 270;
    private const string LongRepo = "warehouse-inventory-reconciliation-service";

    public static MatrixTheoryData<bool> Poses => new([false, true]);

    public static MatrixTheoryData<bool, double> Texts => new([false, true], [33d / 17, Largest]);

    public static MatrixTheoryData<bool, double> Docked => new([false, true], [1, 1.5]);

    // why: under a docked Start the page is lower; up to 1.5x it still holds the whole box
    [Theory]
    [MemberData(nameof(Docked))]
    public Task Start_stays_under_the_page_up_to_one_and_a_half_times_the_text(bool open, double text) => OnUi(text, () =>
    {
        var (window, view) = Open("9-start", open);
        Assert.True(view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus());
        view.Fit(Edges(open), Keyboard(open));
        Dispatcher.UIThread.RunJobs();

        var start = view.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "StartButton", StringComparison.Ordinal));
        Assert.Null(start.FindAncestorOfType<ScrollViewer>());
        window.Close();
    });

    // why: a computer's long name wraps the line under Start, and a docked Start then leaves the page less
    [Theory]
    [MemberData(nameof(Poses))]
    public Task Start_stays_under_the_page_under_a_long_computer_name(bool open) => OnUi(1, () =>
    {
        var (window, view) = Open("9-start", open);
        view.GetVisualDescendants().OfType<StartView>().Single().DataContext = Form("the-build-machine-in-the-office-on-the-third-floor");
        Dispatcher.UIThread.RunJobs();
        Assert.True(view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus());
        view.Fit(Edges(open), Keyboard(open));
        Dispatcher.UIThread.RunJobs();

        var start = view.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "StartButton", StringComparison.Ordinal));
        Assert.Null(start.FindAncestorOfType<ScrollViewer>());
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Texts))]
    public Task A_long_prompt_fits_the_page_above_the_keyboard_with_its_cursor_in_sight(bool open, double text) => OnUi(text, () =>
    {
        var (window, view) = Open("9-start", open);
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);
        Assert.True(box.Focus());
        view.Fit(Edges(open), Keyboard(open));
        Dispatcher.UIThread.RunJobs();

        box.Text = string.Concat(Enumerable.Repeat("Retry three times and then stop. ", 8));
        box.CaretIndex = box.Text.Length;
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var page = view.GetVisualDescendants().OfType<StartView>().Single().FindControl<ScrollViewer>("Page")!;
        Assert.True(box.Bounds.Height <= page.Viewport.Height + 0.5, string.Create(CultureInfo.InvariantCulture, $"the box is {box.Bounds.Height} high in a page of {page.Viewport.Height}"));
        var presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        var cursor = presenter.TextLayout.HitTestTextPosition(box.CaretIndex);
        var at = presenter.TranslatePoint(cursor.Position, window)!.Value.Y;
        var top = page.TranslatePoint(default, window)!.Value.Y;
        Assert.True(at >= top - 0.5 && at + cursor.Height <= top + page.Viewport.Height + 0.5, string.Create(CultureInfo.InvariantCulture, $"the cursor's line is at {at}, the page from {top} for {page.Viewport.Height}"));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task The_worktree_switch_is_as_high_as_a_finger_needs(bool open) => OnUi(1, () =>
    {
        var (window, view) = Open("9-start", open);
        var choice = view.GetVisualDescendants().OfType<ToggleSwitch>().Single(static s => s.IsEffectivelyVisible);
        choice.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Assert.True(choice.Bounds.Height >= 44, string.Create(CultureInfo.InvariantCulture, $"the switch is {choice.Bounds.Height} high"));

        var pill = choice.GetVisualDescendants().OfType<Control>().Single(static c => string.Equals(c.Name, "SwitchKnobBounds", StringComparison.Ordinal));
        Assert.Equal(choice.Bounds.Height / 2, pill.TranslatePoint(new Point(0, pill.Bounds.Height / 2), choice)!.Value.Y, 0.5);

        // why: a hit is found in what was last drawn
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        var area = new Rect(choice.TranslatePoint(default, window)!.Value, choice.Bounds.Size);
        foreach (var spot in (Point[])[new(area.Center.X, area.Top + 2), new(area.Center.X, area.Bottom - 2)])
        {
            var hit = Assert.IsType<Visual>(window.InputHitTest(spot), exactMatch: false);
            Assert.Contains(choice, hit.GetSelfAndVisualAncestors());
        }

        window.Close();
    });

    // a row and its choices, with a repo name that has no space to break at
    [Theory]
    [MemberData(nameof(Poses))]
    public Task Every_row_of_an_open_list_is_whole_and_reachable(bool open) => OnUi(Largest, () =>
    {
        var (window, view) = Open("9-start", open);
        var form = Form("studio-mac");
        view.GetVisualDescendants().OfType<StartView>().Single().DataContext = form;
        Dispatcher.UIThread.RunJobs();
        foreach (var row in form.Rows)
        {
            row.Toggle.Execute(parameter: null);
            Dispatcher.UIThread.RunJobs();
            view.Fit(Edges(open), Keyboard(open));
            Dispatcher.UIThread.RunJobs();
            var rows = view.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("row")).ToList();
            Assert.True(rows.Count > form.Rows.Count, "no list is open");
            var page = view.GetVisualDescendants().OfType<StartView>().Single().FindControl<ScrollViewer>("Page")!;
            foreach (var button in rows)
            {
                button.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                var area = new Rect(button.TranslatePoint(default, window)!.Value, button.Bounds.Size);
                Assert.True(area.Height >= 44 && area.Left >= 0 && area.Right <= (open ? 866 : 381) + 0.5 && area.Top < window.Height - Keyboard(open), $"{AutomationProperties.GetName(button)} stands at {area}");
                var bottom = page.TranslatePoint(default, window)!.Value.Y + page.Viewport.Height;
                Assert.True(button.Bounds.Height > page.Viewport.Height || area.Bottom <= bottom + 0.5, $"{AutomationProperties.GetName(button)} stands at {area}, the page ends at {bottom}");
                Assert.All(button.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible), static t =>
                    Assert.True(t.TextLayout.Width <= t.Bounds.Width + 0.5 && t.TextLayout.TextLines.Sum(static l => l.Length) >= t.Text!.Length, $"'{t.Text}' is cut"));
            }

            row.Toggle.Execute(parameter: null);
            Dispatcher.UIThread.RunJobs();
        }

        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task Each_box_of_the_computer_form_stays_above_the_keyboard_and_shows_a_whole_port(bool open) => OnUi(Largest, () =>
    {
        var (window, view) = Open("2-add-computer", open);
        foreach (var box in view.GetVisualDescendants().OfType<TextBox>().Where(static b => b.IsEffectivelyVisible).ToList())
        {
            var name = AutomationProperties.GetName(box);
            if (string.Equals(name, "Port", StringComparison.Ordinal))
            {
                box.Text = "65535";
            }

            Assert.True(box.Focus(Avalonia.Input.NavigationMethod.Tab));
            view.Fit(Edges(open), Keyboard(open));
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            var area = new Rect(box.TranslatePoint(default, window)!.Value, box.Bounds.Size);
            Assert.True(area.Height >= 44 && area.Top >= 0 && area.Bottom <= window.Height - Keyboard(open) + 0.5, $"{name} stands at {area}");
            if (string.Equals(name, "Port", StringComparison.Ordinal))
            {
                var presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();
                var shown = presenter.FindAncestorOfType<ScrollViewer>()!.Viewport.Width;
                Assert.True(presenter.TextLayout.Width <= shown + 0.5, string.Create(CultureInfo.InvariantCulture, $"the port needs {presenter.TextLayout.Width} and has {shown}"));
            }
        }

        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task A_port_takes_five_digits_and_leaves_the_user_its_room(bool open) => OnUi(Largest, () =>
    {
        var (window, view) = Open("2-add-computer", open);
        TextBox Named(string name) => view.GetVisualDescendants().OfType<TextBox>().Single(b => string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));
        var port = Named("Port");
        Assert.True(port.Focus());
        port.SelectAll();
        window.KeyTextInput("123456789");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("12345", port.Text);
        Assert.True(Named("User").Bounds.Width >= 100, string.Create(CultureInfo.InvariantCulture, $"\"User\" is {Named("User").Bounds.Width} wide"));
        window.Close();
    });

    private static StartViewModel Form(string computer, bool signedIn = true)
    {
        var never = new TaskCompletionSource<Result<AgentStartedView>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var choices = new AgentLastStartView(
            LongRepo,
            "codex",
            [new(LongRepo, Onboarded: true), new("api", Onboarded: true)],
            [new("codex", "Codex", Installed: true, signedIn, "codex login"), new("claude-code", "Claude Code", Installed: true, SignedIn: false)]);
        var form = new StartViewModel(new StartPorts(
            static () => computer,
            _ => Task.FromResult<Result<AgentLastStartView>>(choices),
            _ => never.Task,
            static () => "actid0001",
            KeptPrompt.InMemory(),
            static () => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task,
            TimeProvider.System,
            static (_, _) => { }));
        form.Reload.Execute(parameter: null);
        return form;
    }

    private static int Keyboard(bool open) => open ? OpenKeyboard : ClosedKeyboard;

    private static Thickness Edges(bool open) => open ? default : new Thickness(0, 0, 85, 0);

    private static (Window Window, PhoneView View) Open(string fixture, bool open)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = open ? 866 : 466, Height = open ? 669 : 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Fit(Edges(open), 0);
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(StartLargeTextTests).Assembly).Dispatch(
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

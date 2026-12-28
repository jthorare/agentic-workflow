using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// What the sweep of every page at the largest text does not see: how much of a typed answer shows, and whether a control is as high as a finger
/// needs. On the Duo: closed with the status column at the right, and open.
/// </summary>
[Trait("Lane", "integration")]
public sealed class LargeTextRestTests
{
    private const double Largest = 53d / 17;

    public static MatrixTheoryData<bool, double> Poses => new([false, true], [1, 1.5, Largest]);

    [Theory]
    [MemberData(nameof(Poses))]
    public Task A_long_answer_shows_two_whole_lines_and_Send_is_reachable(bool open, double text) => OnUi(text, () =>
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
            Dispatcher.UIThread.RunJobs();
        }

        var box = view.GetVisualDescendants().OfType<TextBox>().First(static b => b.IsEffectivelyVisible);
        box.Text = string.Concat(Enumerable.Repeat("Retry three times and then stop. ", 10));
        Dispatcher.UIThread.RunJobs();

        var presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        var shown = presenter.FindAncestorOfType<ScrollViewer>()!.Viewport.Height;
        var line = presenter.TextLayout.TextLines[0].Height;
        Assert.True(shown >= (2 * line) - 0.5, string.Create(CultureInfo.InvariantCulture, $"the box shows {shown} of lines {line} high"));
        if (text < 2)
        {
            Assert.True(box.Bounds.Height <= 120.5, string.Create(CultureInfo.InvariantCulture, $"the box is {box.Bounds.Height} high"));
        }

        var keyboard = open ? 268 : 270;
        _ = box.Focus();
        view.Fit(Edges(open), keyboard);
        Dispatcher.UIThread.RunJobs();
        var send = view.GetVisualDescendants().OfType<Button>().First(static b => b.IsEffectivelyVisible && Equals(b.Content, "Send answer"));
        send.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var area = new Rect(send.TranslatePoint(default, window)!.Value, send.Bounds.Size);
        Assert.True(area.Top >= 0 && area.Bottom <= window.Height - keyboard + 0.5, string.Create(CultureInfo.InvariantCulture, $"Send answer is at {area}"));
        window.Close();
    });

    public static MatrixTheoryData<string, bool, double> Switches => new(["L3-lock-settings", "11-remove"], [false, true], [1, Largest]);

    [Theory]
    [MemberData(nameof(Switches))]
    public Task A_switch_is_as_high_as_a_finger_needs_with_its_pill_in_the_middle(string fixture, bool open, double text) => OnUi(text, () =>
    {
        var (window, view) = Open(fixture, open);
        var choice = view.GetVisualDescendants().OfType<ToggleSwitch>().Single();
        var area = new Rect(choice.TranslatePoint(default, window)!.Value, choice.Bounds.Size);
        Assert.True(area.Height >= 44 && area.Width >= 44, string.Create(CultureInfo.InvariantCulture, $"the switch is at {area}"));

        var pill = choice.GetVisualDescendants().OfType<Control>().Single(static c => string.Equals(c.Name, "SwitchKnobBounds", StringComparison.Ordinal));
        var middle = pill.TranslatePoint(new Point(0, pill.Bounds.Height / 2), choice)!.Value.Y;
        Assert.Equal(choice.Bounds.Height / 2, middle, 0.5);

        // why: a hit is found in what was last drawn, and a busy session may not have drawn this window yet
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        foreach (var spot in (Point[])[new(area.Center.X, area.Top + 2), new(area.Center.X, area.Bottom - 2)])
        {
            var hit = Assert.IsType<Visual>(window.InputHitTest(spot), exactMatch: false);
            Assert.Contains(choice, hit.GetSelfAndVisualAncestors());
        }

        window.Close();
    });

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

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LargeTextRestTests).Assembly).Dispatch(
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

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Every page at iOS's largest text: no text and no button lies outside the page, or outside what clips it.</summary>
[Trait("Lane", "integration")]
public sealed class LargestTextSweepTests
{
    private const double Largest = 53d / 17;
    private const double Edge = 0.5;

    public static MatrixTheoryData<string, bool> Pages => new(PhoneFixtures.Names, [false, true]);

    [Theory]
    [MemberData(nameof(Pages))]
    public Task Nothing_lies_outside_the_page_at_the_largest_text(string fixture, bool open) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LargestTextSweepTests).Assembly).Dispatch(
        () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, Largest);
            try
            {
                var view = new PhoneView();
                view.Slot.Content = PhoneFixtures.Make(fixture);
                var (width, height) = open ? (866.0, 669.0) : (381.0, 678.0);
                var window = new Window { Width = width, Height = height, Content = view };
                window.Show();
                Dispatcher.UIThread.RunJobs();

                var outside = string.Join('\n', Outside(window).Select(static line => line.ReplaceLineEndings(" ")));
                Assert.True(outside.Length == 0, "OUT\n" + outside + "\nEND");
                window.Close();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);

    private static IEnumerable<string> Outside(Window window) => window.GetVisualDescendants().OfType<Control>()
        .Where(static c => c.IsEffectivelyVisible && (c is TextBlock { Text.Length: > 0 } || (c is Button or TextBox or ToggleSwitch && c.TemplatedParent is null)))
        .SelectMany(c => new[] { CutShort(c), Beyond(c, window) })
        .OfType<string>();

    private static string Named(Control control) => control is TextBlock text ? $"text '{text.Text}'" : $"{control.GetType().Name} '{(control as ContentControl)?.Content}'";

    // a text that needs more room than it was given, unless it says so with an ellipsis
    private static string? CutShort(Control control) =>
        control is TextBlock text && text.TextTrimming == TextTrimming.None
        && (text.TextLayout.Width > text.Bounds.Width + Edge || text.TextLayout.Height > text.Bounds.Height + Edge)
            ? string.Create(CultureInfo.InvariantCulture, $"{Named(control)} needs {text.TextLayout.Width:0}x{text.TextLayout.Height:0} and has {text.Bounds.Width:0}x{text.Bounds.Height:0}")
            : null;

    // what lies over the edge of the window, or of something that clips it; what a page scrolls to is inside it
    private static string? Beyond(Control control, Window window)
    {
        if (control.TranslatePoint(default, window) is not { } at)
        {
            return null;
        }

        var area = new Rect(at, control.Bounds.Size);
        var (across, down) = (false, false);
        foreach (var above in control.GetVisualAncestors().OfType<Control>())
        {
            var (wide, tall) = Scrolls(above);
            (across, down) = (across || wide, down || tall);

            if (above is not Window && !above.ClipToBounds)
            {
                continue;
            }

            var within = new Rect(above.TranslatePoint(default, window)!.Value, above.Bounds.Size);
            if (IsOver(within, area, across, down))
            {
                return $"{Named(control)} is at {area}, outside {above.GetType().Name} at {within}";
            }
        }

        return null;
    }

    // why: the presenter is what clips what its viewer scrolls, and it comes before the viewer on the way up
    private static (bool Across, bool Down) Scrolls(Control above) =>
        (above as ScrollViewer ?? (above as ScrollContentPresenter)?.TemplatedParent as ScrollViewer) is { } side
            ? (side.Extent.Width > side.Viewport.Width + Edge, side.Extent.Height > side.Viewport.Height + Edge)
            : (false, false);

    private static bool IsOver(Rect within, Rect area, bool across, bool down) =>
        (!across && !Holds(within.Left, within.Right, area.Left, area.Right)) || (!down && !Holds(within.Top, within.Bottom, area.Top, area.Bottom));

    private static bool Holds(double from, double to, double start, double end) => start >= from - Edge && end <= to + Edge;
}

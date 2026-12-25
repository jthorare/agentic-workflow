using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Every page at iOS's largest text: no text and no button lies outside the page, or outside what clips it.</summary>
[Trait("Lane", "integration")]
public sealed class LargestTextSweepTests
{
    private const double Largest = 53d / 17;
    private const double Edge = 0.5;
    private const double Reach = 44;

    private const string Note = "the note about a tap that did not go through takes the closed page: words of it are lost, and the list under it shows 38 points";
    private const string Head = "what stands above the chat takes the closed page, and the chat shows nothing";

    // real faults that a few lines of layout do not repair: each of these pages is closed, and must still fail, so that a repair takes it off this list
    private static readonly Dictionary<string, string> _known = new(StringComparer.Ordinal)
    {
        ["6b-boards-refused"] = Note,
        ["7c-needs-you-not-sent"] = Note,
        ["9e-mate-asks"] = Head,
        ["9j-mate-command"] = Head,
    };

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
                try
                {
                    window.Show();
                    Dispatcher.UIThread.RunJobs();

                    var outside = string.Join('\n', Outside(window).Select(static line => line.ReplaceLineEndings(" ")));
                    var known = open ? null : _known.GetValueOrDefault(fixture);
                    Assert.True(
                        outside.Length == 0 == (known is null),
                        known is null ? "Cut off or out of reach at the largest text:\n" + outside : $"{fixture} is whole now: take it off the list of known cases ({known})");
                }
                finally
                {
                    window.Close();
                }
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);

    private static IEnumerable<string> Outside(Window window) => window.GetVisualDescendants().OfType<Control>()
        .Where(static c => c.IsEffectivelyVisible && (c is TextBlock { Text.Length: > 0 } || (c is Button or TextBox or ToggleSwitch && c.TemplatedParent is null)))
        .SelectMany(c => new[] { CutShort(c), Beyond(c, window), Squeezed(c, window) })
        .OfType<string>();

    private static string Named(Control control) => control is TextBlock text ? $"text '{text.Text}'" : $"{control.GetType().Name} '{(control as ContentControl)?.Content}'";

    // a text that needs more room than it was given, unless it says so with an ellipsis
    private static string? CutShort(Control control) =>
        control is TextBlock text && text.TextTrimming == TextTrimming.None
        && (text.TextLayout.Width > text.Bounds.Width + Edge || text.TextLayout.Height > text.Bounds.Height + Edge || LeavesOut(text))
            ? string.Create(CultureInfo.InvariantCulture, $"{Named(control)} needs {text.TextLayout.Width:0}x{text.TextLayout.Height:0} and has {text.Bounds.Width:0}x{text.Bounds.Height:0}, with {LaidOut(text)} of {text.Text!.Length} characters laid out")
            : null;

    // why: the layout leaves out a line that does not fit, so what is left measures as whole
    private static bool LeavesOut(TextBlock text) => LaidOut(text) < text.Text!.Length;

    private static int LaidOut(TextBlock text) => text.TextLayout.TextLines.Sum(static line => line.Length);

    // what a page scrolls to counts as inside it only when the part that scrolls shows enough of it at once: a button's height, or all of a smaller control
    private static string? Squeezed(Control control, Window window)
    {
        foreach (var side in control.GetVisualAncestors().OfType<ScrollViewer>())
        {
            var (across, down) = (side.Extent.Width > side.Viewport.Width + Edge, side.Extent.Height > side.Viewport.Height + Edge);
            if ((!across && !down) || IsChatUnderAQuestion(side))
            {
                continue;
            }

            var seen = Seen(side, window);
            if ((across && seen.Width + Edge < Math.Min(Reach, control.Bounds.Width)) || (down && seen.Height + Edge < Math.Min(Reach, control.Bounds.Height)))
            {
                return string.Create(CultureInfo.InvariantCulture, $"{Named(control)} scrolls in a part that shows only {seen.Width:0}x{seen.Height:0} of the page");
            }
        }

        return null;
    }

    // the named exception: the chat makes way while the Mate asks "are you sure" (issue 6309)
    private static bool IsChatUnderAQuestion(ScrollViewer side) =>
        side.GetVisualAncestors().OfType<Control>().Any(static c => string.Equals(c.Name, "Chat", StringComparison.Ordinal))
        && side.FindAncestorOfType<PhoneMateView>()?.DataContext is MateTab { Mate.IsAsking: true };

    // the part of a scroller that its page shows: up to the next one that scrolls, which answers for the rest, or else up to the window
    private static Rect Seen(ScrollViewer side, Window window)
    {
        var seen = new Rect(side.TranslatePoint(default, window)!.Value, side.Bounds.Size);
        foreach (var above in side.GetVisualAncestors().OfType<Control>())
        {
            if (Scrolls(above) is not (false, false))
            {
                return seen;
            }

            if (above.ClipToBounds)
            {
                seen = seen.Intersect(new Rect(above.TranslatePoint(default, window)!.Value, above.Bounds.Size));
            }
        }

        return seen.Intersect(new Rect(window.ClientSize));
    }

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

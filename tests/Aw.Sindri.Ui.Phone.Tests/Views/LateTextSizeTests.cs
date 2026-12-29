using System.Globalization;
using Avalonia;
using Avalonia.Automation;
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

/// <summary>
/// The phone's text size changes while a page shows: every text and button then stands where it would if the page had opened at that size,
/// and going back to the normal size puts each one where it was. No word is cut at any of these points.
/// </summary>
[Trait("Lane", "integration")]
public sealed class LateTextSizeTests
{
    private const double Largest = 53d / 17;
    private const double Within = 1;

    // What may differ, and why. The element is the name a failure prints.
    private static readonly (string Fixture, string Element, string Reason)[] _allowed = [];

    public static TheoryData<string> Pages => [.. PhoneFixtures.Names];

    // why: two windows for each fixture, each folded open in place as the phone does it. A window is not shared between
    // fixtures: a page must be new at the normal size. LargestTextSweepTests covers a page that is new on the open phone.
    [Theory]
    [MemberData(nameof(Pages))]
    public Task A_page_that_is_open_follows_the_text_size_like_a_new_one(string fixture) => OnUi(() =>
    {
        var found = new List<string>();
        var (closed, open) = Changed(fixture, found);
        var (newClosed, newOpen) = OpenedLarge(fixture, found);
        foreach (var (pose, live, fresh) in new[] { ("closed", closed, newClosed), ("open", open, newOpen) })
        {
            found.AddRange(Differences(fixture, $"{pose}, opened at the largest text", fresh, "changed to it while open", live.Large));
            found.AddRange(Differences(fixture, $"{pose}, at the normal text", live.Normal, "back from the largest", live.Back));
        }

        Assert.True(found.Count == 0, string.Create(CultureInfo.InvariantCulture, $"{fixture}:\n{string.Join('\n', found)}"));
    });

    // the fault that got past the other tests: the title grew above the Wall's row, which kept its own place and its old arrange
    [Fact]
    public Task The_Wall_shows_the_whole_word_Type_after_a_change_to_the_largest_text() => OnUi(() =>
    {
        var window = Show("8-live-wall");
        try
        {
            PhoneTextScale.Apply(Application.Current!.Resources, Largest);
            Dispatcher.UIThread.RunJobs();

            var types = window.GetVisualDescendants().OfType<Button>()
                .Where(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Type", StringComparison.Ordinal))
                .ToList();
            Assert.NotEmpty(types);
            foreach (var type in types)
            {
                var word = Assert.Single(type.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible);
                var needs = TitleText.WidthOf(word.Text!, new Typeface(word.FontFamily, word.FontStyle, word.FontWeight), word.FontSize);
                Assert.True(word.Bounds.Width >= needs - Within, string.Create(CultureInfo.InvariantCulture, $"'{word.Text}' needs {needs:0.#} wide and has {word.Bounds.Width:0.#}"));
            }
        }
        finally
        {
            window.Close();
        }
    });

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LateTextSizeTests).Assembly).Dispatch(
        () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
            try
            {
                body();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }
        },
        TestContext.Current.CancellationToken);

    private static (Sizes Closed, Sizes Open) Changed(string fixture, List<string> found)
    {
        var window = Show(fixture);
        try
        {
            var closed = ThereAndBack(window, "closed", found);
            Unfold(window);
            return (closed, ThereAndBack(window, "open", found));
        }
        finally
        {
            window.Close();
        }
    }

    private static Sizes ThereAndBack(Window window, string pose, List<string> found)
    {
        var resources = Application.Current!.Resources;
        var normal = Read(window, $"{pose}, at the normal text", found);
        PhoneTextScale.Apply(resources, Largest);
        Dispatcher.UIThread.RunJobs();
        var large = Read(window, $"{pose}, after the change to the largest text", found);
        PhoneTextScale.Apply(resources, 1);
        Dispatcher.UIThread.RunJobs();
        return new(normal, large, Read(window, $"{pose}, back at the normal text", found));
    }

    private static (List<Placed> Closed, List<Placed> Open) OpenedLarge(string fixture, List<string> found)
    {
        PhoneTextScale.Apply(Application.Current!.Resources, Largest);
        var window = Show(fixture);
        try
        {
            var closed = Read(window, "closed, opened at the largest text", found);
            Unfold(window);
            return (closed, Read(window, "open, opened at the largest text", found));
        }
        finally
        {
            window.Close();
        }
    }

    // why: PhoneView with the fixture in its slot is what the app shows, so a tab's page has its title and the tab bar
    private static Window Show(string fixture)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Unfold(Window window)
    {
        window.Width = 866;
        window.Height = 669;
        Dispatcher.UIThread.RunJobs();
    }

    // every visible text, box, button and scrolling part with its place; a word that is cut goes to "found"
    private static List<Placed> Read(Window window, string when, List<string> found)
    {
        var shown = window.GetVisualDescendants().OfType<Control>()
            .Where(static c => c.IsEffectivelyVisible && (c is TextBlock { Text.Length: > 0 } || (c is Button or TextBox or ToggleSwitch or ScrollViewer && c.TemplatedParent is null)))
            .ToList();
        found.AddRange(shown.OfType<TextBlock>()
            .Select(text => Cut(text) is { } how ? string.Create(CultureInfo.InvariantCulture, $"{Named(text)} {when}: {how}") : null)
            .OfType<string>());
        return [.. shown.Select(c => new Placed(Named(c), Place(c, window)))];
    }

    private static string Named(Control control)
    {
        var words = control switch
        {
            TextBlock text => text.Text,
            ContentControl { Content: string content } => content,
            _ => AutomationProperties.GetName(control),
        };
        return $"{control.GetType().Name} '{words}'";
    }

    // why: inside a part that scrolls the place is taken in what scrolls, as two ways to one size may leave the page scrolled differently
    private static Rect Place(Control control, Window window)
    {
        var page = control.GetVisualAncestors().OfType<ScrollContentPresenter>().FirstOrDefault()?.Child;
        var at = control.TranslatePoint(default, page ?? window) ?? default;
        return new Rect(at, control.Bounds.Size);
    }

    // a text that says with an ellipsis that it is shortened is not cut; a word wider than its whole room has to break
    private static string? Cut(TextBlock text)
    {
        if (text.TextTrimming != TextTrimming.None)
        {
            return null;
        }

        var said = text.Text!;
        var room = text.Bounds.Width - text.Padding.Left - text.Padding.Right;
        var face = new Typeface(text.FontFamily, text.FontStyle, text.FontWeight);
        if (text.TextWrapping == TextWrapping.NoWrap)
        {
            var needed = said.Split('\n').Max(line => TitleText.WidthOf(line, face, text.FontSize));
            return needed > room + Within ? string.Create(CultureInfo.InvariantCulture, $"it needs {needed:0.#} wide and has {room:0.#}") : null;
        }

        return CutWrapped(text, face, room);
    }

    private static string? CutWrapped(TextBlock text, Typeface face, double room)
    {
        var said = text.Text!;
        var lines = text.TextLayout.TextLines;
        if (lines.Sum(static line => line.Length) < said.Length)
        {
            return string.Create(CultureInfo.InvariantCulture, $"not all of it is laid out in {text.Bounds.Width:0.#}x{text.Bounds.Height:0.#}");
        }

        foreach (var end in lines.SkipLast(1).Select(static line => line.FirstTextSourceIndex + line.Length))
        {
            if (InsideWord(said, end) && TitleText.WidthOf(WordAt(said, end), face, text.FontSize) <= room)
            {
                return string.Create(CultureInfo.InvariantCulture, $"a line breaks inside '{WordAt(said, end)}' in {room:0.#} wide");
            }
        }

        return null;
    }

    private static bool InsideWord(string said, int end) =>
        end > 0 && end < said.Length && !char.IsWhiteSpace(said[end - 1]) && !char.IsWhiteSpace(said[end]) && said[end - 1] is not ('-' or '/');

    private static string WordAt(string said, int at)
    {
        var (from, to) = (at, at);
        while (from > 0 && !char.IsWhiteSpace(said[from - 1]) && said[from - 1] is not ('-' or '/'))
        {
            from--;
        }

        while (to < said.Length && !char.IsWhiteSpace(said[to]) && said[to] is not ('-' or '/'))
        {
            to++;
        }

        return said[from..to];
    }

    // elements of one name are paired from the top down
    private static IEnumerable<string> Differences(string fixture, string first, List<Placed> expected, string second, List<Placed> got)
    {
        var names = expected.Concat(got).Select(static p => p.Element).Distinct(StringComparer.Ordinal)
            .Where(name => !_allowed.Any(a => string.Equals(a.Fixture, fixture, StringComparison.Ordinal) && string.Equals(a.Element, name, StringComparison.Ordinal)));
        foreach (var name in names)
        {
            var (ones, others) = (Of(expected, name), Of(got, name));
            if (ones.Count != others.Count)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"{name}: {ones.Count} {first}, {others.Count} {second}");
                continue;
            }

            foreach (var (one, other) in ones.Zip(others))
            {
                if (!Near(one, other))
                {
                    yield return string.Create(CultureInfo.InvariantCulture, $"{name}: {first} {one}, {second} {other}");
                }
            }
        }
    }

    private static List<Rect> Of(List<Placed> all, string name) =>
        [.. all.Where(p => string.Equals(p.Element, name, StringComparison.Ordinal)).Select(static p => p.At).OrderBy(static r => r.Y).ThenBy(static r => r.X)];

    private static bool Near(Rect one, Rect other) =>
        Math.Abs(one.X - other.X) <= Within && Math.Abs(one.Y - other.Y) <= Within
        && Math.Abs(one.Width - other.Width) <= Within && Math.Abs(one.Height - other.Height) <= Within;

    private sealed record Placed(string Element, Rect At);

    private sealed record Sizes(List<Placed> Normal, List<Placed> Large, List<Placed> Back);
}

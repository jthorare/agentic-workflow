using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Each sample page of a waiting, copied or cut line draws that line inside the part of the phone that shows.</summary>
[Trait("Lane", "integration")]
public sealed class WaitingLineTests
{
    // why: iOS's largest text is 53 points where 17 is the default
    private const double Largest = 53d / 17;

    // docked under the board's page, so it shows without a scroll at every size
    private const string Docked = "6h-boards-card-moving";

    // each page's line, the box where a person types to bring it, and the button whose tap brought it
    private static readonly Dictionary<string, (string Words, string? Box, string? Tapped)> _pages = new(StringComparer.Ordinal)
    {
        ["5b-install-steps-copied"] = (PhoneLabels.Copied, null, null),
        ["6a-card-reply-releasing"] = (CardLabels.Releasing, null, "Yes, release"),
        [Docked] = (CardLabels.Moving, null, null),
        ["6i-card-reply-taking-back"] = (CardLabels.TakingBack, null, "Take back"),
        ["6t-card-reply-cut"] = ("The text was cut at 4,000 characters.", "Reply", null),
        ["7j-needs-you-sending"] = (PhoneLabels.SendingAnswer, null, null),
        ["9x-start-cut-text"] = ("The text was cut at 8,000 characters.", "PromptBox", null),
        ["10e-usage-stopped-home-waits"] = ("Retry the order export: Codex stopped at its usage limit", null, null),
        ["12n-session-cut-text"] = ("The text was cut at 4,000 characters.", "Message", null),
    };

    public static MatrixTheoryData<string, bool, bool> Pages => new(_pages.Keys, [false, true], [false, true]);

    [Theory]
    [MemberData(nameof(Pages))]
    public Task The_line_is_inside_the_part_that_shows(string name, bool open, bool largest) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(WaitingLineTests).Assembly).Dispatch(
        () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, largest ? Largest : 1);
            try
            {
                Check(name, open, largest);
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);

    private static void Check(string name, bool open, bool largest)
    {
        var (words, box, tapped) = _pages[name];
        var (window, view, keyboard) = Open(name, open, box);
        PhoneFixtures.Act(name, view);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var line = window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && string.Equals(t.Text, words, StringComparison.Ordinal));
        Assert.NotNull(line);

        // why: at normal text the line shows where the person stands after the tap. At the largest they scroll to it, unless it is docked, or the app has to bring it up over the keyboard.
        if (!largest && tapped is not null)
        {
            window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, tapped, StringComparison.Ordinal)).BringIntoView();
        }
        else if (largest && box is null && !string.Equals(name, Docked, StringComparison.Ordinal))
        {
            line.BringIntoView();
        }

        Dispatcher.UIThread.RunJobs();
        AssertShows(line, window, keyboard);
        window.Close();
    }

    // The closed phone or the open one, with the keyboard up and the box focused where the person types.
    private static (Window Window, PhoneView View, double Keyboard) Open(string name, bool open, string? box)
    {
        var (width, height, keyboard) = open ? (866.0, 669.0, 268.0) : (381.0, 678.0, 304.0);
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(name);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        if (box is null)
        {
            return (window, view, 0);
        }

        var typed = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && string.Equals(b.Name, box, StringComparison.Ordinal));
        Assert.True(typed.Focus());
        view.Fit(default, keyboard);
        Dispatcher.UIThread.RunJobs();
        return (window, view, keyboard);
    }

    // the whole line, inside the page that scrolls it and over the keyboard
    private static void AssertShows(TextBlock line, Window window, double keyboard)
    {
        var at = Area(line, window);
        var shows = new Rect(0, 0, window.Width, window.Height - keyboard);
        if (line.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() is { } page)
        {
            shows = shows.Intersect(Area(page, window));
        }

        Assert.True(
            at.Left >= shows.Left - 0.5 && at.Right <= shows.Right + 0.5 && at.Top >= shows.Top - 0.5 && at.Bottom <= shows.Bottom + 0.5,
            $"the line stands at {at}, what shows is {shows}");
    }

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
}

using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// The line of a computer that is still starting (issue 6055): the steps keep their place when it arrives, it is brought into view once, and before that it is
/// neither read out nor touched.
/// </summary>
[Trait("Lane", "integration")]
public sealed class ConnectingPlaceTests
{
    // iOS's largest text size draws body text at 53 points where the default is 17
    private const double Largest = 53d / 17;
    private const string Line = "studio-mac is still starting. This phone tries again by itself.";

    private static readonly string[] _card = ["studio-mac is still starting", "Try again in a moment."];

    public static MatrixTheoryData<bool, double> Poses => new([false, true], [1, 1.5, Largest]);

    [Theory]
    [MemberData(nameof(Poses))]
    public Task The_title_and_the_steps_keep_their_place_and_the_line_is_whole_in_view(bool open, double text) => OnUi(text, () =>
    {
        var (window, screen) = Open(open);
        var before = Places(window);

        Arrive(screen);

        Assert.Equal(before.Count, Places(window).Count);
        var line = Shown(window);
        var page = line.FindAncestorOfType<ScrollViewer>()!;
        // why: the page may scroll to show the line, so a place is one in the page and not on the glass
        Assert.Equal(before, Places(window));
        var (top, area) = (Area(page, window).Top, Area(line, window));
        Assert.True(area.Top >= top - 0.5 && area.Bottom <= window.Height + 0.5, string.Create(CultureInfo.InvariantCulture, $"the line is at {area}, the page from {top} to {window.Height}"));
        Assert.True(line.TextLayout.Width <= line.Bounds.Width + 0.5, "the line is cut at the side");
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task A_person_who_scrolls_away_after_it_arrived_is_left_alone(bool open, double text) => OnUi(text, () =>
    {
        var (window, screen) = Open(open);
        Arrive(screen);
        var page = Shown(window).FindAncestorOfType<ScrollViewer>()!;
        page.Offset = default;
        Dispatcher.UIThread.RunJobs();

        // the next try goes through the first steps again and waits again
        screen.Follow(LinkPhase.CheckingSindri);
        Arrive(screen);
        window.Width -= 1;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, page.Offset.Y);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task Before_it_arrives_the_line_is_not_read_out_and_not_touched(bool open, double text) => OnUi(text, () =>
    {
        var (window, screen) = Open(open);

        Fingers.Draw(window);
        Assert.DoesNotContain(Line, Read(window), StringComparer.Ordinal);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>().Where(static t => string.Equals(t.Text, Line, StringComparison.Ordinal)), t =>
            t.IsEffectivelyVisible && window.InputHitTest(Area(t, window).Center) == t);

        Arrive(screen);

        _ = Assert.Single(Read(window), static n => string.Equals(n, Line, StringComparison.Ordinal));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task The_card_after_the_tries_keeps_its_words_and_its_button_within_reach(bool open, double text) => OnUi(text, () =>
    {
        var (window, _) = Open(PhoneFixtures.Make("5.16-still-starting"), open);
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).ToList();
        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Try again", StringComparison.Ordinal));

        foreach (var words in _card)
        {
            var found = texts.Single(t => string.Equals(t.Text, words, StringComparison.Ordinal));
            Assert.True(found.TextLayout.Width <= found.Bounds.Width + 0.5, $"'{words}' is cut at the side");
        }

        button.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var area = Area(button, window);
        Assert.True(button.Bounds.Height >= 44 && area.Top >= 0 && area.Bottom <= window.Height + 0.5, $"the button is at {area}");
        window.Close();
    });

    private static (Window Window, ConnectingViewModel Screen) Open(bool open)
    {
        var screen = (ConnectingViewModel)PhoneFixtures.Make("4-connecting");
        return (Open(screen, open).Window, screen);
    }

    private static (Window Window, PhoneView View) Open(object page, bool open)
    {
        var view = new PhoneView();
        view.Slot.Content = page;
        var (width, height) = open ? (866.0, 669.0) : (381.0, 678.0);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static void Arrive(ConnectingViewModel screen)
    {
        screen.Follow(LinkState.WaitingForSindri);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    // Where the title and each step stand inside the page, wherever it is scrolled to
    private static List<Rect> Places(Window window)
    {
        var parts = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && (t.DataContext is ConnectStep || (t is TitleText && string.Equals(t.Text, "Connecting\u2026", StringComparison.Ordinal)))).ToList();
        var page = parts[0].FindAncestorOfType<ScrollViewer>()!;
        return [.. parts.Select(t => new Rect(t.TranslatePoint(default, window)!.Value + page.Offset, t.Bounds.Size))];
    }

    private static TextBlock Shown(Window window) => window.GetVisualDescendants().OfType<TextBlock>()
        .Single(static t => t.IsEffectivelyVisible && t.Opacity > 0 && string.Equals(t.Text, Line, StringComparison.Ordinal) && t.GetVisualAncestors().All(static a => a.Opacity > 0));

    // The names a screen reader finds
    private static List<string> Read(Window window)
    {
        var names = new List<string>();
        Walk(ControlAutomationPeer.CreatePeerForElement(window), names);
        return names;
    }

    private static void Walk(AutomationPeer peer, List<string> names)
    {
        names.Add(peer.GetName());
        foreach (var child in peer.GetChildren())
        {
            Walk(child, names);
        }
    }

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConnectingPlaceTests).Assembly).Dispatch(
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

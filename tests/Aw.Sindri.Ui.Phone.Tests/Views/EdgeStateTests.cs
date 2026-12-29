using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What a person meets on the closed Duo when something goes wrong: it is said, and the way on is in reach.</summary>
[Trait("Lane", "integration")]
public sealed class EdgeStateTests
{
    private const double Largest = 53d / 17;

    [Fact]
    public Task VoiceOver_says_that_the_open_card_is_gone() => OnUi("6q-boards-card-gone", 1, static window =>
    {
        var gone = Text(window, CardLabels.Gone);

        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(gone));
    });

    [Fact]
    public Task VoiceOver_says_why_a_computer_gets_no_notifications() => OnUi("L4c-notifications-failed", 1, static window =>
    {
        var line = Text(window, "Apple gave this phone no address for notifications.");

        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(line));
    });

    [Fact]
    public Task VoiceOver_is_not_told_of_a_computer_that_has_no_fault() => OnUi("L4-notifications", 1, static window =>
    {
        var lines = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && t.DataContext is NoticeRow && t.Classes.Contains("phone-caption")).ToList();

        Assert.NotEmpty(lines);
        Assert.All(lines, static line => Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(line)));
    });

    [Fact]
    public Task Try_again_stands_under_the_computers_and_above_the_notes() => OnUi("L4c-notifications-failed", Largest, static window =>
    {
        var again = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && b.Content is "Try again");
        var note = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Text?.StartsWith("The text goes through Apple", StringComparison.Ordinal) == true);

        Assert.True(again.TranslatePoint(default, window)!.Value.Y < note.TranslatePoint(default, window)!.Value.Y);
    });

    [Fact]
    public Task A_refused_lock_change_is_brought_into_view_at_the_largest_text() => OnUi("L3b-lock-settings-refused", Largest, static window =>
    {
        var why = Text(window, PhoneLabels.LockUnchanged);
        var page = why.FindAncestorOfType<ScrollViewer>()!;

        Assert.InRange(why.TranslatePoint(default, page)!.Value.Y, 0, page.Bounds.Height - why.Bounds.Height + 0.5);
    });

    [Fact]
    public Task The_walls_message_grows_with_the_text_size() => OnUi("8k-live-wall-unread", Largest, static window =>
    {
        var message = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Text?.StartsWith("Couldn't read the sessions", StringComparison.Ordinal) == true);

        Assert.Equal(16 * Largest, message.FontSize, 3);
    });

    [Fact]
    public Task Try_again_is_in_reach_under_a_long_error_at_the_largest_text() => WallScreen.OnUi(Largest, static async () =>
    {
        var error = new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri is still starting on the computer and can't answer yet (fix: wait a moment, then try again)");
        using var wall = new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(error),
            static target => new PhoneTerminal(new FakeTerminals(), static () => RemoteSindri.Address(5000), target),
            new FakeTimeProvider());
        var view = new PhoneView();
        view.Slot.Content = new PhoneWallView { DataContext = wall };
        // why: the bare view has no head and no tab bar, so they are taken off the closed Duo's 678 points here
        var window = new Window { Width = 381, Height = 478, Content = view };
        window.Show();
        wall.Show();
        await wall.Refresh(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        var again = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && b.Content is "Try again");
        var scroll = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Text?.Contains("Sindri is still starting", StringComparison.Ordinal) == true)
            .FindAncestorOfType<ScrollViewer>()!;
        // why: the sentence scrolls on its own and the button stays under it, so that it is in reach without a scroll
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, "the error is too short to prove anything");
        Assert.InRange(again.TranslatePoint(default, window)!.Value.Y, 0, window.Bounds.Height - again.Bounds.Height + 0.5);
        window.Close();
    });

    [Fact]
    public Task A_link_that_did_not_open_is_copied_whole() => WallScreen.OnUi(1, static async () =>
    {
        const string Address = "https://github.com/acme/shop/pull/88?tab=files&q=a%20b";
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("6r-card-link-failed");
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var copy = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && b.Content is "Copy link");
        _ = Assert.IsType<LinkNote>(copy.DataContext).Open(new Uri(Address), static (_, _) => Task.FromResult(false));
        Dispatcher.UIThread.RunJobs();

        copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Address, await window.Clipboard!.TryGetTextAsync());
        window.Close();
    });

    [Fact]
    public Task A_link_that_did_not_open_is_forgotten_once_it_opens() => OnUi("6r-card-link-failed", 1, static window =>
    {
        var why = Text(window, CardLabels.LinkFailed + " https://github.com/acme/shop/pull/88");
        var copy = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && b.Content is "Copy link");
        var note = Assert.IsType<LinkNote>(copy.DataContext);

        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(why));

        _ = note.Open(new Uri("https://github.com/acme/shop/pull/88"), static (_, _) => Task.FromResult(true));
        Dispatcher.UIThread.RunJobs();

        Assert.False(why.IsEffectivelyVisible);
        Assert.False(copy.IsEffectivelyVisible);
    });

    [Fact]
    public Task A_chat_link_to_the_computer_says_that_it_only_opens_there() => OnUi("9v-mate-link-on-computer", 1, static window =>
    {
        var why = Text(window, "This only opens on the computer, not on this phone. http://localhost:3000/orders");

        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(why));
        _ = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && b.Content is "Copy link");
    });

    private static TextBlock Text(Window window, string words) =>
        Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, words, StringComparison.Ordinal));

    private static Task OnUi(string fixture, double scale, Action<Window> check) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EdgeStateTests).Assembly).Dispatch(
        () =>
        {
            // why: the session's app is PhoneApp, set by TestAppBuilder
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, scale);
            try
            {
                var view = new PhoneView();
                view.Slot.Content = PhoneFixtures.Make(fixture);
                var window = new Window { Width = 381, Height = 678, Content = view };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                check(window);
                window.Close();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);
}

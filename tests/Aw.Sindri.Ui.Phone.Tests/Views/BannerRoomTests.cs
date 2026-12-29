using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The away banner's room: its sentence is read, and the page under it is still there (issue 6226).</summary>
[Trait("Lane", "integration")]
public sealed class BannerRoomTests
{
    // iOS's largest text size draws body text at 53 points where the default is 17
    private const double Largest = 53d / 17;
    private const string Name = "Abcdefghijklmnopqrst";

    public static MatrixTheoryData<LinkFailure, double, double> Reasons => new(Enum.GetValues<LinkFailure>(), [381, 866], [1, Largest]);

    [Theory]
    [MemberData(nameof(Reasons))]
    public Task The_sentence_keeps_its_words_whole_and_leaves_the_page(LinkFailure reason, double width, double text) => OnUi(text, () =>
    {
        // the link gave up, then the link that is being made again
        foreach (var again in (bool[])[false, true])
        {
            var (window, home) = Show(Name, width);
            home.Follow(LinkState.Failed(reason));
            if (again)
            {
                home.Follow(LinkState.Reconnecting(2, detail: null, reason));
            }

            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Try again", home.RetryLabel);
            var (banner, words, button) = Parts(window, home);
            Assert.True(again || button.IsEffectivelyVisible, "a link that gave up has no button to try again");
            AssertRoom(window, banner, words, button, text);

            home.Drop();
            window.Close();
        }
    });

    // why: the room decides, not the text size: a long name at the default size needs the whole width too
    [Fact]
    public Task A_very_long_name_at_the_default_size_puts_the_button_under() => OnUi(1, () =>
    {
        var (window, home) = Show(new string('n', 40), 381);
        home.Follow(LinkState.Failed(LinkFailure.ConnectionRefused));
        home.Follow(LinkState.Reconnecting(2, detail: null, LinkFailure.ConnectionRefused));
        Dispatcher.UIThread.RunJobs();
        var (_, words, button) = Parts(window, home);

        Lines.NoWordIsCut(words);
        Assert.True(Area(button, window).Top >= Area(words, window).Bottom);
        home.Drop();
        window.Close();
    });

    private static void AssertRoom(Window window, Border banner, TextBlock words, Button button, double text)
    {
        var width = window.Width;
        var said = Area(words, window);

        Lines.NoWordIsCut(words);
        Assert.True(said.Width >= 7 * words.FontSize, Number($"the sentence has {said.Width} of width"));
        // why: this Home has no tabs; 80 is more than the tab bar takes
        var page = window.Height - 80;
        Assert.True(banner.Bounds.Height <= 0.45 * page, Number($"the banner is {banner.Bounds.Height} of {page}"));
        if (button.IsEffectivelyVisible)
        {
            var pressed = Area(button, window);
            Assert.True(Area(banner, window).Inflate(0.5).Contains(pressed), $"the button is at {pressed}, outside the banner");
            Assert.True(pressed.Height >= 44 && pressed.Width >= 44, $"the button is {pressed.Size}");
            Assert.False(said.Intersects(pressed), $"the button at {pressed} covers the sentence at {said}");
            if (text <= 1)
            {
                Assert.True(pressed.Left >= said.Right && pressed.Top < said.Bottom, $"the button at {pressed} is not beside the sentence at {said}");
            }
            else if (width < 600)
            {
                Assert.True(pressed.Top >= said.Bottom, $"the button at {pressed} is not under the sentence at {said}");
            }
        }
    }

    // why: the page under the banner must not jump while a person reads or taps
    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task The_banner_does_not_grow_when_its_button_shows(double width) => OnUi(1, () =>
    {
        var (window, home) = Show("Bench", width);
        home.Follow(LinkState.Reconnecting(1));
        Dispatcher.UIThread.RunJobs();
        var banner = Assert.Single(window.GetVisualDescendants().OfType<Border>(), static b => b.Classes.Contains("banner"));
        var button = Assert.Single(banner.GetVisualDescendants().OfType<Button>());
        Assert.False(button.IsVisible);
        var before = banner.Bounds.Height;

        home.Follow(LinkState.Failed(LinkFailure.ConnectionRefused));   // the button shows, as it does after 20 seconds
        Dispatcher.UIThread.RunJobs();

        Assert.True(button.IsVisible);
        Assert.Equal(before, banner.Bounds.Height);
        home.Drop();
        window.Close();
    });

    // why: a phone's screen reader also walks to what only holds room
    [Fact]
    public Task A_banner_with_a_button_holds_no_other_words_for_a_screen_reader() => OnUi(1, () =>
    {
        var (window, home) = Show("Bench", 381);
        home.Follow(LinkState.Failed(LinkFailure.ConnectionRefused));
        Dispatcher.UIThread.RunJobs();

        var said = Peers(ControlAutomationPeer.CreatePeerForElement(window)).Select(static p => p.GetName()).ToList();

        Assert.Contains("Try again", said, StringComparer.Ordinal);
        Assert.DoesNotContain("Retry", said, StringComparer.Ordinal);

        // the button's own words hold its room too, so the list above cannot tell them apart
        var room = window.GetVisualDescendants().OfType<WordRoom>().Single(static w => string.Equals(w.Word, "Try again", StringComparison.Ordinal));
        Assert.True(string.IsNullOrEmpty(ControlAutomationPeer.CreatePeerForElement(room).GetName()));
        home.Drop();
        window.Close();
    });

    private static IEnumerable<AutomationPeer> Peers(AutomationPeer from) => from.GetChildren().SelectMany(Peers).Prepend(from);

    private static (Window Window, HomeViewModel Home) Show(string name, double width)
    {
        var home = new HomeViewModel(PhoneRig.Studio with { Name = name }, static () => Task.CompletedTask, static () => { });
        var view = new PhoneView();
        view.Slot.Content = home;
        var window = new Window { Width = width, Height = width < 600 ? 678 : 669, Content = view };
        window.Show();
        return (window, home);
    }

    private static (Border Banner, TextBlock Words, Button Button) Parts(Window window, HomeViewModel home)
    {
        var banner = Assert.Single(window.GetVisualDescendants().OfType<Border>(), static b => b.Classes.Contains("banner"));
        var words = Assert.Single(banner.GetVisualDescendants().OfType<TextBlock>(), t => string.Equals(t.Text, home.Banner, StringComparison.Ordinal));
        return (banner, words, Assert.Single(banner.GetVisualDescendants().OfType<Button>()));
    }

    private static Rect Area(Visual visual, Window window) => new(visual.TranslatePoint(default, window)!.Value, visual.Bounds.Size);

    private static string Number(FormattableString words) => words.ToString(CultureInfo.InvariantCulture);

    private static Task<bool> OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BannerRoomTests).Assembly).Dispatch(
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

            return true;
        },
        TestContext.Current.CancellationToken);
}

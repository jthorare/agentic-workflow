using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Every tab of a computer that answers no call: what is shown and what a screen reader says hold no address and no port (issue 6226).</summary>
[Trait("Lane", "integration")]
public sealed partial class AwayComputerTests
{
    private const string Words = "studio-mac can't be reached right now.";

    private static readonly string[] _failedReads = ["Boards", "Needs You", "Usage"];

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    // why: an address, a host name, or a name or number with a port after it. A time of day has digits on both sides of its colon and is none of them.
    [GeneratedRegex(@"\d{1,3}(\.\d{1,3}){3}|localhost|\.local\b|[\p{L}\]]:\d{1,5}\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Address { get; }

    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task No_tab_shows_or_says_an_address(double width, double height) => OnUi(async () =>
    {
        var (window, home) = await Show(width, height);

        foreach (var page in home.Pages)
        {
            home.Tab = page.Label;
            await page.Model.Reload.Fresh();
            Dispatcher.UIThread.RunJobs();
            var said = Said(window);

            if (page.Model is PendingTab)
            {
                Assert.Contains(said, static s => s.Contains("Phone support is coming soon", StringComparison.Ordinal));
            }
            else
            {
                Assert.Contains(said, static s => s.Contains(Words, StringComparison.Ordinal));
            }

            Assert.All(said, static s => Assert.DoesNotMatch(Address, s));
        }

        window.Close();
    });

    // why: the banner over the tab says it then, and a card under it would say it twice
    [Fact]
    public Task A_tab_adds_no_second_alarm_while_the_link_is_made_again() => OnUi(async () =>
    {
        var (window, home) = await Show(381, 678);
        foreach (var page in home.Pages.Where(static p => _failedReads.Contains(p.Label, StringComparer.Ordinal)))
        {
            home.Tab = page.Label;
            await page.Model.Reload.Fresh();
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(Said(window), static s => s.Contains(Words, StringComparison.Ordinal));
        }

        _rig.Machine.Reachable = false;
        _rig.Transport.Drop();
        await _rig.Until(() => !home.IsLive);

        foreach (var page in home.Pages.Where(static p => _failedReads.Contains(p.Label, StringComparer.Ordinal)))
        {
            home.Tab = page.Label;
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(Said(window), static s => s.Contains(Words, StringComparison.Ordinal));
        }

        window.Close();
    });

    // why: a button that changed its width would wrap the line beside it anew, and the page under it would move
    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task The_banner_keeps_its_height_while_a_tap_s_try_runs(double text) => OnUi(async () =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var trying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var home = new HomeViewModel(PhoneRig.Studio, static () => Task.CompletedTask, static () => { }, banner: new AwayBanner(tryNow: () => trying.Task));
            home.Follow(LinkState.Failed(LinkFailure.ConnectionRefused));
            home.Follow(LinkState.Reconnecting(2, detail: null, LinkFailure.ConnectionRefused));
            var view = new PhoneView();
            view.Slot.Content = home;
            var window = new Window { Width = 381, Height = 678, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var banner = Assert.Single(window.GetVisualDescendants().OfType<Border>(), static b => b.Classes.Contains("banner"));
            var button = Assert.Single(banner.GetVisualDescendants().OfType<Button>());
            var before = (banner.Bounds.Height, button.Bounds.Width);

            var tapped = home.Retry.Run();
            Dispatcher.UIThread.RunJobs();

            Assert.False(button.IsEffectivelyEnabled);
            Assert.Contains("Trying…", Said(window), StringComparer.Ordinal);
            Assert.Equal(before, (banner.Bounds.Height, button.Bounds.Width));
            trying.SetResult();
            await tapped;
            home.Drop();
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    private static List<string> Said(Window window) =>
    [
        .. window.GetVisualDescendants().OfType<Control>().Where(static c => c.IsEffectivelyVisible)
            .SelectMany(static c => new[] { (c as TextBlock)?.Text, (c as TextBox)?.Text, (c as ContentControl)?.Content as string, AutomationProperties.GetName(c), AutomationProperties.GetHelpText(c) })
            .OfType<string>().Where(static s => s.Length > 0),
    ];

    private async Task<(Window Window, HomeViewModel Home)> Show(double width, double height)
    {
        await _rig.Paired(PhoneRig.Studio);
        foreach (var route in (string[])["GET /sindri/needs-you", "GET /sindri/decisions", "GET /sindri/boards"])
        {
            _rig.Sindri.Drop(route);
        }

        if (_rig.App.Screen is LockViewModel locked)
        {
            await locked.Unlock.Run();
        }

        var window = new Window { Width = width, Height = height, Content = new PhoneView { DataContext = _rig.App } };
        window.Show();
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        Dispatcher.UIThread.RunJobs();
        return (window, home);
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AwayComputerTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}

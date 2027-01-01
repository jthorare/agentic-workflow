using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The page takes touches from the moment the link returns, with no pause while the away banner goes: closed Duo.</summary>
[Trait("Lane", "integration")]
public sealed class BannerTapTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private int _opened;

    [Fact]
    public Task A_tap_in_the_frame_the_link_returns_in_counts() => OnUi((window, home) =>
    {
        home.Follow(LinkState.Connected(7415));

        Tap(window);

        Assert.Equal(1, _opened);
    });

    [Fact]
    public Task A_link_that_returns_twice_takes_each_tap() => OnUi((window, home) =>
    {
        home.Follow(LinkState.Connected(7415));
        Tap(window);
        home.Follow(LinkState.Reconnecting(1));
        home.Follow(LinkState.Connected(7415));

        Tap(window);

        Assert.Equal(2, _opened);
    });

    private static Button Pill(Window window) => Assert.Single(
        window.GetVisualDescendants().OfType<Button>(), static b => b.Classes.Contains("computer"));

    private static void Tap(Window window)
    {
        Fingers.Draw(window);
        var spot = Fingers.Middle(window, Pill(window));
        window.MouseDown(spot, MouseButton.Left);
        window.MouseUp(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    // the app's frame over a link that is away, then what the test does when it returns
    private Task<bool> OnUi(Action<Window, HomeViewModel> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BannerTapTests).Assembly).Dispatch(
        () =>
        {
            var home = new HomeViewModel(PhoneRig.Studio, static () => Task.CompletedTask, () => _opened++, banner: new AwayBanner(clock: _clock));
            var view = new PhoneView();
            view.Slot.Content = home;
            var window = new Window { Width = 381, Height = 678, Content = view };
            window.Show();
            home.Follow(LinkState.Reconnecting(1));
            Dispatcher.UIThread.RunJobs();
            try
            {
                body(window, home);
            }
            finally
            {
                home.Drop();
                window.Close();
            }

            return true;
        },
        TestContext.Current.CancellationToken);
}

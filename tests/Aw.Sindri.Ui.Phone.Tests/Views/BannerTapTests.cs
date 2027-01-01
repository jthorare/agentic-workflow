using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The away banner pulls the page up as the link returns, so for a moment the page takes no touch: closed Duo.</summary>
[Trait("Lane", "integration")]
public sealed class BannerTapTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private int _opened;

    [Fact]
    public Task A_tap_just_after_the_link_returns_presses_nothing() => OnUi((window, home) =>
    {
        home.Follow(LinkState.Connected(7415));

        Pass(HomeView.TouchHold - TimeSpan.FromMilliseconds(1));
        Tap(window);
        Assert.Equal(0, _opened);

        Pass(TimeSpan.FromMilliseconds(1));
        Tap(window);
        Assert.Equal(1, _opened);
    });

    // why: the link can drop and return again within the hold, or after it
    [Theory]
    [InlineData(0.5)]
    [InlineData(2)]
    public Task A_link_that_returns_twice_holds_again_and_then_lets_go(double away) => OnUi((window, home) =>
    {
        home.Follow(LinkState.Connected(7415));
        Pass(HomeView.TouchHold * away);
        home.Follow(LinkState.Reconnecting(1));
        home.Follow(LinkState.Connected(7415));

        Pass(HomeView.TouchHold * 0.75);
        Tap(window);
        Assert.Equal(0, _opened);

        Pass(HomeView.TouchHold * 0.25);
        Tap(window);
        Assert.Equal(1, _opened);
    });

    // why: a screen reader presses without touching the glass
    [Fact]
    public Task A_screen_reader_presses_during_the_hold() => OnUi((window, home) =>
    {
        home.Follow(LinkState.Connected(7415));
        Dispatcher.UIThread.RunJobs();

        ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(Pill(window))).Invoke();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, _opened);
    });

    [Fact]
    public Task A_view_that_goes_during_the_hold_takes_touches_when_it_comes_back() => OnUi((window, home) =>
    {
        home.Follow(LinkState.Connected(7415));
        var view = window.Content;

        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        window.Content = view;
        Tap(window);

        Assert.Equal(1, _opened);
    });

    // why: the tabs come up before they are told that the link is there, and nobody saw a banner leave
    [Fact]
    public Task A_tap_right_after_a_computer_opens_presses() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BannerTapTests).Assembly).Dispatch(
        async () =>
        {
            var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
            await rig.Paired(PhoneRig.Studio);
            var window = new Window { Width = 381, Height = 678, Content = new PhoneView { DataContext = rig.App } };
            window.Show();
            if (rig.App.Screen is LockViewModel locked)
            {
                await locked.Unlock.Run();
            }

            await rig.Tap();
            await rig.Until(() => rig.App.Screen is HomeViewModel { IsLive: true });
            Tap(window);

            Assert.IsNotType<HomeViewModel>(rig.App.Screen);   // the computer's button opens the list
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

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

    private void Pass(TimeSpan time)
    {
        _clock.Advance(time);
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

using System.Net;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>The banner switch's row on the Settings page (issue 3026).</summary>
[Lane(TestLane.Integration)]
public sealed class BannerSwitchViewTests
{
    [Fact]
    public async Task The_switch_shows_once_Sindri_answers_and_turns_the_banner_off() =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BannerSwitchViewTests).Assembly)
            .Dispatch(async () =>
            {
                var server = new FakeSindriApi { BannersAnswer = new(HttpStatusCode.OK, """{"banners":true}""") };
                var banners = new BannerSwitchViewModel(static () => new Uri("http://127.0.0.1:7410/"), server, TimeProvider.System);
                var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { }) { Banners = banners };
                var window = new Window { Width = 900, Height = 600, Content = new SettingsView { DataContext = settings } };
                window.Show();
                await banners.Refresh(TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var toggle = window.GetLogicalDescendants().OfType<ToggleSwitch>().Single(c => c.Name == "BannersSwitch");
                FrameFile.Save(window, "settings-banner-switch");

                Assert.Equal((true, true), (toggle.IsEffectivelyVisible, toggle.IsChecked));
                toggle.IsChecked = false;
                Dispatcher.UIThread.RunJobs();

                Assert.False(Assert.Single(server.BannerWrites));
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return true;
            }, TestContext.Current.CancellationToken);
}

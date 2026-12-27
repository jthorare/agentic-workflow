using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Infrastructure.Notifications;

namespace Aw.Sindri.Tests.Setup;

/// <summary>Doctor's 'setup:banners' line (GitHub #1111): terminal-notifier on a Mac and notify-send on Linux decide whether any desktop banner is shown.</summary>
[Lane(TestLane.Unit)]
public sealed class BannerDoctorChecksTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_Mac_without_terminal_notifier_warns_that_banners_are_off_and_names_the_fix()
    {
        var checks = await new BannerDoctorChecks(isMacOs: true, static () => null, isLinux: false, static () => null).Run(Token);

        Assert.Equal(new DoctorCheck("setup:banners", CheckState.Warn, "desktop banners are off: terminal-notifier isn't installed", "brew install terminal-notifier (or rerun ./setup.sh)"), Assert.Single(checks));
    }

    [Fact]
    public async Task A_Mac_with_terminal_notifier_is_ok()
    {
        var check = Assert.Single(await new BannerDoctorChecks(isMacOs: true, static () => "/opt/homebrew/bin/terminal-notifier", isLinux: false, static () => null).Run(Token));

        Assert.Equal((CheckState.Ok, null), (check.State, check.Fix));
    }

    [Fact]
    public async Task A_Mac_that_has_notifications_off_for_terminal_notifier_warns_and_says_where_to_turn_them_on()
    {
        var check = Assert.Single(await new BannerDoctorChecks(isMacOs: true, static () => "/opt/homebrew/bin/terminal-notifier", isLinux: false, static () => null, static () => true).Run(Token));

        Assert.Equal(new DoctorCheck("setup:banners", CheckState.Warn, "macOS notifications are off for terminal-notifier.", "Turn them on in System Settings > Notifications."), check);
    }

    [Fact]
    public async Task Other_systems_get_no_line() =>
        Assert.Empty(await new BannerDoctorChecks(isMacOs: false, static () => null, isLinux: false, static () => null).Run(Token));

    [Fact]
    public async Task Linux_without_notify_send_warns_that_banners_are_off_and_names_the_fix()
    {
        var check = Assert.Single(await new BannerDoctorChecks(isMacOs: false, static () => null, isLinux: true, static () => null).Run(Token));

        Assert.Equal(new DoctorCheck("setup:banners", CheckState.Warn, "desktop banners are off: notify-send isn't installed", "install libnotify (Debian and Ubuntu: sudo apt-get install libnotify-bin)"), check);
    }

    [Fact]
    public async Task Linux_with_notify_send_is_ok()
    {
        var check = Assert.Single(await new BannerDoctorChecks(isMacOs: false, static () => null, isLinux: true, static () => "/usr/bin/notify-send").Run(Token));

        Assert.Equal((CheckState.Ok, null), (check.State, check.Fix));
    }
}

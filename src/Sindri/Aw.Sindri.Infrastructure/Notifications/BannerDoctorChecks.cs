using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>
/// Doctor's 'setup:banners' line (GitHub #1111, #3026): a desktop banner needs terminal-notifier on macOS (an osascript banner's click opens Script Editor,
/// see <see cref="NotifierCommand"/>) and notify-send on Linux. Without it no banner appears, so doctor says so, as it does when macOS has notifications off for terminal-notifier. Elsewhere there is no line.
/// </summary>
/// <param name="isMacOs">Whether this box is a Mac.</param>
/// <param name="terminalNotifier">Finds terminal-notifier on PATH; null when it is not there.</param>
/// <param name="isLinux">Whether this box runs Linux.</param>
/// <param name="notifySend">Finds notify-send on PATH; null when it is not there.</param>
/// <param name="turnedOff">Whether terminal-notifier's last run found notifications off; null for no run to ask.</param>
internal sealed class BannerDoctorChecks(bool isMacOs, Func<string?> terminalNotifier, bool isLinux, Func<string?> notifySend, Func<bool>? turnedOff = null) : IDoctorChecks
{
    internal const string Name = "setup:banners";

    public ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        if (isMacOs && terminalNotifier() is not null && turnedOff?.Invoke() is true)
        {
            return ValueTask.FromResult<IReadOnlyList<DoctorCheck>>(
                [new DoctorCheck(Name, CheckState.Warn, "macOS notifications are off for terminal-notifier.", "Turn them on in System Settings > Notifications.")]);
        }

        if (isMacOs)
        {
            return Line(terminalNotifier(), "terminal-notifier", "brew install terminal-notifier (or rerun ./setup.sh)");
        }

        return isLinux
            ? Line(notifySend(), "notify-send", "install libnotify (Debian and Ubuntu: sudo apt-get install libnotify-bin)")
            : ValueTask.FromResult<IReadOnlyList<DoctorCheck>>([]);
    }

    private static ValueTask<IReadOnlyList<DoctorCheck>> Line(string? found, string program, string fix)
    {
        var check = found is { Length: > 0 }
            ? new DoctorCheck(Name, CheckState.Ok, $"desktop banners go through {found}", Fix: null)
            : new DoctorCheck(Name, CheckState.Warn, $"desktop banners are off: {program} isn't installed", fix);
        return ValueTask.FromResult<IReadOnlyList<DoctorCheck>>([check]);
    }
}

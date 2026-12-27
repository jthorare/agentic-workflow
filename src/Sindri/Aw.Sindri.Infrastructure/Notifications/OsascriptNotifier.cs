using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>
/// macOS notifications (engine spec §6.3: "shown as a macOS notification when one is available") through 'terminal-notifier',
/// whose click runs 'sindri-ui &lt;link&gt;' (see <see cref="NotifierCommand"/>). An osascript banner does have a click action, but it
/// opens Script Editor, not the app, so none is posted: without terminal-notifier or a deep link, elsewhere, or when it doesn't
/// finish within 5 s, nothing is shown. The notifications file is the record, and a notice is never failed for want of a banner.
/// </summary>
/// <param name="isMacOs">Whether this box is a Mac.</param>
/// <param name="onPath">Finds a program on PATH.</param>
/// <param name="uiBinary">The full path of the app's binary.</param>
/// <param name="log">Where it is said, once until a banner shows again, that macOS has notifications off for terminal-notifier.</param>
internal sealed partial class OsascriptNotifier(bool isMacOs, Func<string, string?> onPath, string uiBinary, ILogger<OsascriptNotifier> log) : IOsNotifier
{
    /// <summary>terminal-notifier's exit code when macOS has notifications turned off for it.</summary>
    private const int TurnedOff = 3;

    private bool _said;

    public async ValueTask Show(string title, string text, string? deepLink, CancellationToken cancellationToken)
    {
        if (!isMacOs)
        {
            return;
        }

        var notifier = onPath("terminal-notifier");
        if (notifier is null || deepLink is null || !NotifierCommand.Shows(deepLink, notifier))
        {
            return;
        }

        var command = NotifierCommand.For(title, text, deepLink, notifier, uiBinary);
        var ended = await BannerProcesses.Run(command, BannerProcesses.Budget, cancellationToken).ConfigureAwait(false);
        if (ended?.ExitCode is TurnedOff && !_said)
        {
            _said = true;
            LogTurnedOff();
        }
        else if (ended?.ExitCode is 0)
        {
            _said = false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No banner was shown: macOS notifications are off for terminal-notifier. Turn them on in System Settings > Notifications.")]
    private partial void LogTurnedOff();
}

namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>
/// macOS notifications (engine spec §6.3: "shown as a macOS notification when one is available") through 'terminal-notifier',
/// whose click runs 'sindri-ui &lt;link&gt;' (see <see cref="NotifierCommand"/>). An osascript banner does have a click action, but it
/// opens Script Editor, not the app, so none is posted: without terminal-notifier or a deep link, elsewhere, or when it doesn't
/// finish within 5 s, nothing is shown. The notifications file is the record, and a notice is never failed for want of a banner.
/// </summary>
internal sealed class OsascriptNotifier : IOsNotifier
{
    public async ValueTask Show(string title, string text, string? deepLink, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var notifier = NotifierCommand.OnPath("terminal-notifier");
        if (notifier is null || deepLink is null || !NotifierCommand.Shows(deepLink, notifier))
        {
            return;
        }

        var command = NotifierCommand.For(title, text, deepLink, notifier, NotifierCommand.UiBinary(Environment.GetEnvironmentVariable, AppContext.BaseDirectory));
        await BannerProcesses.Run(command, cancellationToken).ConfigureAwait(false);
    }
}

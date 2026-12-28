namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>
/// Linux notifications through 'notify-send'. Without it no banner is shown, the notifications file is the record and 'sindri doctor' says so.
/// A 'notify-send' that knows actions waits for the click and the app is then started with the link; an older one shows the banner with no click.
/// The waiting process ends with its banner, and when this notifier is disposed (serve stops).
/// </summary>
/// <param name="onPath">Finds a program on PATH.</param>
/// <param name="uiBinary">The full path of the app's binary.</param>
internal sealed class NotifySendNotifier(Func<string, string?> onPath, string uiBinary) : IOsNotifier, IDisposable
{
    private readonly CancellationTokenSource _stopped = new();

    public async ValueTask Show(string title, string text, string? deepLink, CancellationToken cancellationToken)
    {
        if (onPath("notify-send") is not { } notifySend)
        {
            return;
        }

        if (deepLink is not null && NotifierCommand.IsDeepLink(deepLink) && await KnowsActions(notifySend, cancellationToken).ConfigureAwait(false))
        {
            // not awaited: a banner stays for as long as the person leaves it
            _ = OpenOnClick(NotifierCommand.ForNotifySendClick(title, text, notifySend), deepLink);
            return;
        }

        _ = await BannerProcesses.Run(NotifierCommand.ForNotifySend(title, text, notifySend), BannerProcesses.Budget, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _stopped.Cancel();   // kills every waiting notify-send before it returns
        _stopped.Dispose();
    }

    private static async ValueTask<bool> KnowsActions(string notifySend, CancellationToken cancellationToken) =>
        await BannerProcesses.Run(new(notifySend, ["--help"]), BannerProcesses.Budget, cancellationToken).ConfigureAwait(false) is { Output: var help }
        && help.Contains("--action", StringComparison.Ordinal);

    private async Task OpenOnClick(NotifierCommand.BannerProcess banner, string deepLink)
    {
        try
        {
            var ended = await BannerProcesses.Run(banner, Timeout.InfiniteTimeSpan, _stopped.Token).ConfigureAwait(false);
            if (string.Equals(ended?.Output.Trim(), NotifierCommand.Clicked, StringComparison.Ordinal))
            {
                BannerProcesses.Open(new(uiBinary, [deepLink]));
            }
        }
        catch (OperationCanceledException)
        {
            // serve stops
        }
    }
}

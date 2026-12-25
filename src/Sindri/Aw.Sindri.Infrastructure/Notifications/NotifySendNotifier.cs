namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>Linux notifications through 'notify-send'. Without it no banner is shown, the notifications file is the record and 'sindri doctor' says so.</summary>
internal sealed class NotifySendNotifier : IOsNotifier
{
    public async ValueTask Show(string title, string text, string? deepLink, CancellationToken cancellationToken)
    {
        if (NotifierCommand.OnPath("notify-send") is { } notifySend)
        {
            await BannerProcesses.Run(NotifierCommand.ForNotifySend(title, text, notifySend), cancellationToken).ConfigureAwait(false);
        }
    }
}

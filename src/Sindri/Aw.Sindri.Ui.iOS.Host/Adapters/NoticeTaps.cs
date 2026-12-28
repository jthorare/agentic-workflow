using Aw.Sindri.Ui.Phone.Views;
using UserNotifications;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>What iOS says about a notification: the person tapped it, or it arrives while the app is open.</summary>
/// <param name="app">The app.</param>
internal sealed class NoticeTaps(PhoneApp app) : UNUserNotificationCenterDelegate
{
#pragma warning disable MA0155 // why: iOS calls these and waits for the handler, not for a task; an error in them has to end the app
    public override async void DidReceiveNotificationResponse(UNUserNotificationCenter center, UNNotificationResponse response, Action completionHandler)
    {
        var tapped = response.IsDefaultAction ? app.Tapped(Note(response.Notification)) : Task.CompletedTask;
        completionHandler();
        await tapped.ConfigureAwait(true);
    }

    public override async void WillPresentNotification(
        UNUserNotificationCenter center, UNNotification notification, Action<UNNotificationPresentationOptions> completionHandler)
    {
        var seen = await app.Covers(Note(notification)).ConfigureAwait(true);
        completionHandler(seen
            ? UNNotificationPresentationOptions.None
            : UNNotificationPresentationOptions.Banner | UNNotificationPresentationOptions.List | UNNotificationPresentationOptions.Sound);
    }
#pragma warning restore MA0155

    // The word Sindri put beside the text; see ApplePushRequest.
    private static string? Note(UNNotification notification)
    {
        using var key = new NSString("open");
        return (notification.Request.Content.UserInfo.ObjectForKey(key) as NSString)?.ToString();
    }
}

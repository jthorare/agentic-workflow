using Aw.Sindri.Ui.Phone.Intents;
using Aw.Sindri.Ui.Phone.Platform;
using UserNotifications;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>What iOS says about a notification: the person tapped it, answered it, or it arrives while the app is open.</summary>
/// <param name="notices">What each of them does.</param>
internal sealed class NoticeTaps(NoticeHost notices) : UNUserNotificationCenterDelegate
{
#pragma warning disable MA0155 // why: iOS calls these and waits for the handler, not for a task; an error in them has to end the app
    /// <inheritdoc />
    public override async void DidReceiveNotificationResponse(UNUserNotificationCenter center, UNNotificationResponse response, Action completionHandler)
    {
        // iOS may stop a background app as soon as the handler is called, so a reply ends first and a tap is kept first.
        try
        {
            if (!response.IsDismissAction && Read(response.Notification) is { } note)
            {
                await (response is UNTextInputNotificationResponse typed
                    ? notices.Replied(note, response.ActionIdentifier, typed.UserText)
                    : notices.Tapped(note)).ConfigureAwait(true);
            }
        }
        finally
        {
            completionHandler();
        }
    }

    /// <inheritdoc />
    public override async void WillPresentNotification(
        UNUserNotificationCenter center, UNNotification notification, Action<UNNotificationPresentationOptions> completionHandler)
    {
        var seen = Read(notification) is { Reply: null } note && await notices.Covers(note).ConfigureAwait(true);
        completionHandler(seen
            ? UNNotificationPresentationOptions.None
            : UNNotificationPresentationOptions.Banner | UNNotificationPresentationOptions.List | UNNotificationPresentationOptions.Sound);
    }
#pragma warning restore MA0155

    // why the trigger: only Apple's service makes that kind, so a notice without it is this phone's own and may carry a reply
    private static PhoneNote? Read(UNNotification notification)
    {
        var fields = notification.Request.Content.UserInfo;
        return PhoneNote.Read(
            name =>
            {
                using var key = new NSString(name);
                return fields.ObjectForKey(key) switch { NSString text => text.ToString(), NSNumber number => number.StringValue, _ => null };
            },
            new DateTimeOffset((DateTime)notification.Date),
            own: notification.Request.Trigger is not UNPushNotificationTrigger);
    }
}

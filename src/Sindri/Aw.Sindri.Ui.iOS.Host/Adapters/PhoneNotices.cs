using System.Text;
using Aw.Sindri.Ui.Phone.Platform;
using ObjCRuntime;
using UserNotifications;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>The iPhone's notifications: its question, and the address Apple gives. Every call comes on the UI thread.</summary>
internal sealed class PhoneNotices : IPhoneNotices
{
    private TaskCompletionSource<PushAddress?>? _waiting;

    /// <inheritdoc />
    public async Task<NoticeConsent> Permission()
    {
        var settings = await UNUserNotificationCenter.Current.GetNotificationSettingsAsync().ConfigureAwait(true);
        return settings.AuthorizationStatus == UNAuthorizationStatus.NotDetermined ? NoticeConsent.NotAsked
            : settings.AuthorizationStatus == UNAuthorizationStatus.Denied ? NoticeConsent.Denied : NoticeConsent.Allowed;
    }

    /// <inheritdoc />
    public async Task<NoticeConsent> Ask()
    {
        // The answer is read back from the settings, which also hold it when the question failed.
        _ = await UNUserNotificationCenter.Current
            .RequestAuthorizationAsync(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound | UNAuthorizationOptions.Badge)
            .ConfigureAwait(true);
        return await Permission().ConfigureAwait(true);
    }

    /// <inheritdoc />
    public Task<PushAddress?> Address(CancellationToken cancellationToken)
    {
        _waiting ??= new TaskCompletionSource<PushAddress?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = _waiting;
        UIApplication.SharedApplication.RegisterForRemoteNotifications();
        return waiting.Task.WaitAsync(cancellationToken);
    }

    /// <summary>iOS answered the registration.</summary>
    /// <param name="token">The device token, or null when there is none.</param>
    internal void Registered(NSData? token)
    {
        var waiting = Interlocked.Exchange(ref _waiting, value: null);
        PushAddress? address = token is null ? null : new(Convert.ToHexStringLower([.. token]), Service());
        _ = waiting?.TrySetResult(address);
    }

    /// <inheritdoc />
    public async Task<bool> ShowsWhenLocked() =>
        (await UNUserNotificationCenter.Current.GetNotificationSettingsAsync().ConfigureAwait(true)).ShowPreviewsSetting == UNShowPreviewsSetting.Always;

    /// <inheritdoc />
    public void Offer(IReadOnlyList<NoticeCategory> categories)
    {
        using var kinds = new NSSet<UNNotificationCategory>(categories.Select(static c => UNNotificationCategory.FromIdentifier(
            c.Id, [.. c.Actions.Select(Button)], [], c.HiddenText, UNNotificationCategoryOptions.None)).ToArray());
        UNUserNotificationCenter.Current.SetNotificationCategories(kinds);
    }

    /// <inheritdoc />
    public async Task ReplyNotSent(IReadOnlyDictionary<string, string> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        using var content = new UNMutableNotificationContent
        {
            Title = "Your reply may not have arrived",
            Body = "Tap to check it in Sindri and send it again.",
            Sound = UNNotificationSound.Default,
            UserInfo = NSDictionary.FromObjectsAndKeys([.. fields.Values.Select(static v => new NSString(v))],
                [.. fields.Keys.Select(static k => new NSString(k))]),
        };
        using var request = UNNotificationRequest.FromIdentifier($"reply-{Guid.NewGuid():N}", content, trigger: null);
        await UNUserNotificationCenter.Current.AddNotificationRequestAsync(request).ConfigureAwait(true);
    }

    // Every button asks for the phone's owner; one that takes no text opens the app.
    private static UNNotificationAction Button(NoticeAction action) => action.TakesText
        ? UNTextInputNotificationAction.FromIdentifier(action.Id, action.Title, UNNotificationActionOptions.AuthenticationRequired, "Send", "Your reply")
        : UNNotificationAction.FromIdentifier(action.Id, action.Title,
            UNNotificationActionOptions.AuthenticationRequired | UNNotificationActionOptions.Foreground);

    private static string Service()
    {
        var profile = NSBundle.MainBundle.PathForResource("embedded", "mobileprovision");
        return ApsEnvironment.Of(profile is null ? null : File.ReadAllText(profile, Encoding.Latin1), Runtime.Arch == Arch.SIMULATOR);
    }
}

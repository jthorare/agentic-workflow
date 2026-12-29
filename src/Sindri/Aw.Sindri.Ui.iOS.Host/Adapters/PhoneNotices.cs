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
    public async Task<NoticePermission> Permission()
    {
        var settings = await UNUserNotificationCenter.Current.GetNotificationSettingsAsync().ConfigureAwait(true);
        return settings.AuthorizationStatus switch
        {
            UNAuthorizationStatus.NotDetermined => NoticePermission.NotAsked,
            UNAuthorizationStatus.Denied => NoticePermission.Denied,
            _ => NoticePermission.Allowed,
        };
    }

    /// <inheritdoc />
    public async Task<NoticePermission> Ask()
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
        var waiting = Interlocked.Exchange(ref _waiting, null);
        _ = waiting?.TrySetResult(token is null ? null : new PushAddress(Convert.ToHexStringLower(token.ToArray()), Service()));
    }

    private static string Service()
    {
        var profile = NSBundle.MainBundle.PathForResource("embedded", "mobileprovision");
        return ApsEnvironment.Of(profile is null ? null : File.ReadAllText(profile, Encoding.Latin1), Runtime.Arch == Arch.SIMULATOR);
    }
}

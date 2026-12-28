namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>What the phone allows the app to do with notifications.</summary>
public enum NoticePermission
{
    /// <summary>The phone's question wasn't shown yet.</summary>
    NotAsked,

    /// <summary>Notifications are allowed.</summary>
    Allowed,

    /// <summary>The person said no, or turned them off in Settings.</summary>
    Denied,
}

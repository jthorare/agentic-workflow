namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: what the app asks of the phone to get notifications.</summary>
public interface IPhoneNotices
{
    /// <summary>Tells what the phone allows now. It never shows a question.</summary>
    /// <returns>The permission.</returns>
    public Task<NoticePermission> Permission();

    /// <summary>Asks the person to allow notifications. The phone shows its question only the first time; later it answers what was chosen.</summary>
    /// <returns>The permission after the answer.</returns>
    public Task<NoticePermission> Ask();

    /// <summary>Gets this phone's address for notifications, as it is now. It shows no question.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The address, or null when Apple gave none.</returns>
    public Task<PushAddress?> Address(CancellationToken cancellationToken);
}

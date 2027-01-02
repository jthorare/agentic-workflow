namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: what the app asks of the phone to get notifications.</summary>
public interface IPhoneNotices
{
    /// <summary>Tells what the phone allows now. It never shows a question.</summary>
    /// <returns>The permission.</returns>
    public Task<NoticeConsent> Permission();

    /// <summary>Asks the person to allow notifications. The phone shows its question only the first time; later it answers what was chosen.</summary>
    /// <returns>The permission after the answer.</returns>
    public Task<NoticeConsent> Ask();

    /// <summary>Gets this phone's address for notifications, as it is now. It shows no question.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The address, or null when Apple gave none.</returns>
    public Task<PushAddress?> Address(CancellationToken cancellationToken);

    /// <summary>Tells whether the Lock Screen shows a notification's text to anyone.</summary>
    /// <returns>True when previews are always shown.</returns>
    public Task<bool> ShowsWhenLocked();

    /// <summary>Says which buttons each kind of notification has, in place of what was said before.</summary>
    /// <param name="categories">The kinds.</param>
    public void Offer(IReadOnlyList<NoticeCategory> categories);

    /// <summary>Shows a notice of the phone's own that a reply wasn't confirmed. A tap on it brings the fields back.</summary>
    /// <param name="fields">What it carries. The reply is in it, so it is never shown.</param>
    /// <returns>Ends when iOS took it.</returns>
    public Task ReplyNotSent(IReadOnlyDictionary<string, string> fields);
}

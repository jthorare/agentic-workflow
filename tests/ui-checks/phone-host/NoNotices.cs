using Aw.Sindri.Ui.Phone.Platform;

namespace PhoneHost.Testing;

/// <summary>A desktop gets no notifications from Apple: nobody was asked, there is no address, and what the app would show goes to the log.</summary>
internal sealed class NoNotices(Action<string> say) : IPhoneNotices
{
    public Task<NoticeConsent> Permission() => Task.FromResult(NoticeConsent.NotAsked);

    public Task<NoticeConsent> Ask()
    {
        say("asked to allow notifications");
        return Task.FromResult(NoticeConsent.NotAsked);
    }

    public Task<PushAddress?> Address(CancellationToken cancellationToken) => Task.FromResult<PushAddress?>(null);

    public Task<bool> ShowsWhenLocked() => Task.FromResult(false);

    public void Offer(IReadOnlyList<NoticeCategory> categories)
    {
    }

    public Task ReplyNotSent(IReadOnlyDictionary<string, string> fields)
    {
        say("showed a notice that a reply wasn't confirmed");
        return Task.CompletedTask;
    }
}

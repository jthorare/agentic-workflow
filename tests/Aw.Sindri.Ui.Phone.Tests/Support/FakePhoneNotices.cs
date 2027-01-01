using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The phone's notifications, in memory: what the person answers and the address Apple gives.</summary>
internal sealed class FakePhoneNotices : IPhoneNotices
{
    internal static string First { get; } = new('a', 64);

    internal static string Second { get; } = new('b', 64);

    internal NoticeConsent Now { get; set; } = NoticeConsent.NotAsked;

    /// <summary>What the person taps when the phone asks.</summary>
    internal NoticeConsent Answer { get; set; } = NoticeConsent.Allowed;

    /// <summary>The address Apple gives, or null when it gives none.</summary>
    internal string? Given { get; set; } = First;

    internal int Asked { get; private set; }

    public Task<NoticeConsent> Permission() => Task.FromResult(Now);

    public Task<NoticeConsent> Ask()
    {
        Asked++;
        Now = Now == NoticeConsent.NotAsked ? Answer : Now;
        return Task.FromResult(Now);
    }

    internal bool Open { get; set; }

    internal IReadOnlyList<NoticeCategory> Offered { get; private set; } = [];

    internal List<IReadOnlyDictionary<string, string>> NotSent { get; } = [];

    public Task<bool> ShowsWhenLocked() => Task.FromResult(Open);

    public void Offer(IReadOnlyList<NoticeCategory> categories) => Offered = categories;

    public Task ReplyNotSent(IReadOnlyDictionary<string, string> fields)
    {
        NotSent.Add(fields);
        return Task.CompletedTask;
    }

    /// <summary>Set to make Apple answer late: the address comes when the source is set.</summary>
    internal TaskCompletionSource<PushAddress?>? Late { get; set; }

    public Task<PushAddress?> Address(CancellationToken cancellationToken) =>
        Late?.Task ?? Task.FromResult(Given is { } hex ? new PushAddress(hex, "sandbox") : null);
}

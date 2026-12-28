using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The app's settings in memory, with every write kept so a test can look for what must not be there.</summary>
internal sealed class InMemoryPhoneStore : IPhoneStore
{
    internal PhoneData Data { get; set; } = PhoneData.New;

    internal List<string> Writes { get; } = [];

    public PhoneData Load() => Data;

    public void Save(PhoneData data)
    {
        Data = data;
        Writes.Add(string.Join(';', data.Computers.Select(static c => c.ToString())) + $" lock={data.LockOn} after={data.LockAfter}");
    }

    /// <summary>Gets the computers whose chats were removed.</summary>
    internal List<string> Forgotten { get; } = [];

    /// <summary>Gets or sets what to look at when a computer's chats are removed.</summary>
    internal Action? Forgetting { get; set; }

    public void ForgetChats(string computer)
    {
        Forgetting?.Invoke();
        Forgotten.Add(computer);
    }

    internal List<string> ForgottenCards { get; } = [];

    public void ForgetCards(string computer) => ForgottenCards.Add(computer);

    public string? ChatFolder { get; set; }
}

using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Storage;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a tab of one computer is made from.</summary>
/// <param name="Computer">The computer.</param>
/// <param name="Api">Sindri on it, with the phone's device credential.</param>
/// <param name="Address">Where the forward listens now. Read it at each call: a reconnect may forward another port.</param>
/// <param name="Owner">The phone's check that its owner holds it.</param>
/// <param name="Secrets">The phone's saved identity of each computer, for a connection that isn't an <see cref="SindriApiClient"/> call.</param>
/// <param name="Clock">The clock.</param>
/// <param name="Show">Puts a page over the tabs, with Back: a session's terminal, say.</param>
internal sealed record PhoneTabContext(
    Computer Computer, SindriApiClient Api, Func<Uri> Address, IAppLock Owner, ILinkSecrets Secrets, TimeProvider Clock, Action<PhonePage> Show)
{
    /// <summary>Gets what reads the computer's name as it is now: the person may change it while the tabs stay.</summary>
    public Func<string> Name { get; init; } = () => Computer.Name;

    /// <summary>Gets the folder that keeps what was typed into chats and not sent, or null on a phone that keeps none.</summary>
    public string? ChatFolder { get; init; }

    /// <summary>Gets the writes of typed text that wait a moment.</summary>
    public LateWrites Writes { get; init; } = new(Clock);

    /// <summary>Gets what says whether the phone shows the time with 24 hours.</summary>
    public Func<bool> Uses24HourClock { get; init; } = static () => false;

    /// <summary>Gets what has VoiceOver speak a sentence once.</summary>
    public Action<string> Announce { get; init; } = static _ => { };

    /// <summary>Gets the way to a question in Needs You.</summary>
    public NeedsYouDoor NeedsYou { get; } = new();

    /// <summary>Gets what takes a page off that lies over the tabs and brings a tab up, by that tab's view model.</summary>
    public Action<IPhoneTab> BringUp { get; set; } = static _ => { };

    /// <summary>Gets where the start form's prompt is kept.</summary>
    public KeptPrompt Prompt { get; init; } = KeptPrompt.InMemory();
}

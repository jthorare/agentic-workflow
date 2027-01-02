using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Snapshots;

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
    internal string? FeatureMismatch(System.Net.HttpStatusCode? status, string? code, string feature) =>
        RemoteFeatureMismatch.Message(status, code, Computer.Name, feature);

    internal BiometricGate BiometricGate { get; } = new(Owner);

    internal Action<PhoneTabId> Select { get; set; } = static _ => { };

    internal Action<string, string?>? BoardRequested { get; set; }

    internal Action<string, int>? ReviewRequested { get; set; }

    internal Action<MatePromptContext>? MateRequested { get; set; }

    internal Action<string?, string?>? StartRequested { get; set; }

    /// <summary>Takes a notification to its thing in the tab that is about to show.</summary>
    /// <param name="note">The checked notification.</param>
    internal void Arrive(PhoneNote note)
    {
        if (note is { Repo: { } repo, Pull: { } pull })
        {
            ReviewRequested?.Invoke(repo, pull);
        }
        else if (string.Equals(note.Category, NoticeCategories.MateUpdate, StringComparison.Ordinal))
        {
            if (note.Reply is { } reply)
            {
                MateRequested?.Invoke(new MatePromptContext(reply));
            }
        }
        else
        {
            NeedsYou.Tab?.Arrive(note);
        }
    }

    internal void OpenBoard(string boardId, string? cardId = null)
    {
        BoardRequested?.Invoke(boardId, cardId);
        Select(PhoneTabId.Boards);
    }

    internal void OpenReview(string repo, int number)
    {
        ReviewRequested?.Invoke(repo, number);
        Select(PhoneTabId.Reviews);
    }

    internal void OpenMateWithPrompt(MatePromptContext context)
    {
        MateRequested?.Invoke(context);
        Select(PhoneTabId.Mate);
    }

    internal void OpenStartAgent(string? repo = null, string? prompt = null) => StartRequested?.Invoke(repo, prompt);

    internal static int ExternalOpenTaps => LinkNote.ExternalOpenTaps;

    /// <summary>Gets the folder that keeps what was typed into chats and not sent, or null on a phone that keeps none.</summary>
    public string? ChatFolder { get; init; }

    /// <summary>Gets what the tabs of this computer showed last, or null where none of it is kept.</summary>
    public ComputerSnapshots? Snapshots { get; init; }

    /// <summary>Gets the way to a question in Needs You.</summary>
    public NeedsYouDoor NeedsYou { get; } = new();

    /// <summary>Gets what takes a page off that lies over the tabs and brings a tab up, by that tab's view model.</summary>
    public Action<IPhoneTab> BringUp { get; set; } = static _ => { };

    /// <summary>Gets where the start form's prompt is kept.</summary>
    public KeptPrompt Prompt { get; init; } = KeptPrompt.InMemory();

    /// <summary>Gets the boards that the person opens and stars on this computer.</summary>
    public KeptPicks Boards { get; init; } = KeptPicks.InMemory();
}

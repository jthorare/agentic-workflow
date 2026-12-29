using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

// The way to the start form, and the pane of a session just started: it is picked when a read has it, and stays picked while its row id changes.
internal sealed partial class PhoneWallViewModel
{
    // The tmux session's name, sindri-<actId>: the row's id until the agent writes its own, and its host's session before and after.
    private string? _started;
    private string? _followed;

    internal const string Starting = "Starting the new agent…";

    internal const string Ready = "The new agent is ready.";

    internal const string NotRunning = "The new agent isn't running. Look on the computer, or start it again.";

    /// <summary>Gets or sets what opens the form that starts an agent, or null where there is none.</summary>
    public PhoneCommand? StartAgent { get; set; }

    /// <summary>Gets a value indicating whether the plus stands at the end of the row of sessions. The empty wall has its own button.</summary>
    public bool OffersPlus => StartAgent is not null && !OffersStart;

    /// <summary>Gets a value indicating whether the empty wall shows its button that starts an agent.</summary>
    public bool OffersStart => StartAgent is not null && string.Equals(Message, NoSessions, StringComparison.Ordinal);

    /// <summary>Gets what is said about the agent just started; empty when nothing is.</summary>
    public string StartedLine { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets a value indicating whether the new agent is offered, because a person types in another.</summary>
    public bool CanShowStarted { get; }

    /// <summary>Gets a value indicating whether the line can be taken away.</summary>
    public bool CanDismissStarted { get; }

    /// <summary>Gets what shows the offered agent.</summary>
    public PhoneCommand ShowStarted { get; } = new(static () => { });

    /// <summary>Gets what takes the line away.</summary>
    public PhoneCommand DismissStarted { get; } = new(static () => { });

    /// <summary>Gets or sets a value indicating whether a pane has the keyboard; the view sets it.</summary>
    internal bool IsTypingThere { get; set; }

    /// <summary>Gets or sets how long an agent may take to show up before the wall says that it doesn't run.</summary>
    internal TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Picks a session just started, at the first read that has it.</summary>
    /// <param name="session">The session's name.</param>
    internal void Follow(string session) => (_started, _followed) = (session, null);

    private void FollowStarted(IReadOnlyList<SessionRowView> read)
    {
        if (_started is not { } name)
        {
            return;
        }

        if (_followed is { } last && !string.Equals(_selected, last, StringComparison.Ordinal) && IndexOf(last) >= 0)
        {
            _started = null;   // the person picked another one
            return;
        }

        if (read.FirstOrDefault(r => Named(r, name)) is { } row && !string.Equals(row.Ref, _followed, StringComparison.Ordinal))
        {
            // why: under its old id it has not ended, so no picture of it stays
            _ = _sessions.RemoveAll(s => Named(s, name) && !string.Equals(s.Ref, row.Ref, StringComparison.Ordinal));
            (_selected, _first, _followed) = (row.Ref, null, row.Ref);
        }
    }

    private static bool Named(SessionRowView s, string name) =>
        string.Equals(s.Host.Session, name, StringComparison.Ordinal) || string.Equals(s.Id, name, StringComparison.Ordinal);
}

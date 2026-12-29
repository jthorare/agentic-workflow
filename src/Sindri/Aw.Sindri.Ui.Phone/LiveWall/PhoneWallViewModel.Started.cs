using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

// The way to the start form, and the pane of a session just started: it is picked when a read has it, and stays picked while its row id changes.
internal sealed partial class PhoneWallViewModel
{
    // The tmux session's name, sindri-<actId>: the row's id until the agent writes its own, and its host's session before and after.
    private string? _started;
    private string? _followed;
    private string? _offered;   // the new agent's row while a person types in another pane
    private DateTimeOffset _since;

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
    public bool CanShowStarted => _offered is not null;

    /// <summary>Gets a value indicating whether the line can be taken away.</summary>
    public bool CanDismissStarted => string.Equals(StartedLine, NotRunning, StringComparison.Ordinal);

    /// <summary>Gets what shows the offered agent.</summary>
    public PhoneCommand ShowStarted => field ??= new PhoneCommand(() =>
    {
        if (_offered is { } offered)
        {
            Select(offered);
        }
    });

    /// <summary>Gets what takes the line away.</summary>
    public PhoneCommand DismissStarted => field ??= new PhoneCommand(() =>
    {
        _started = null;
        Tell(string.Empty, offered: null);
    });

    /// <summary>Gets or sets a value indicating whether a pane has the keyboard; the view sets it.</summary>
    internal bool IsTypingThere { private get; set; }

    /// <summary>Gets or sets how long an agent may take to show up before the wall says that it doesn't run.</summary>
    internal TimeSpan Patience { private get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Picks a session just started, at the first read that has it.</summary>
    /// <param name="session">The session's name.</param>
    internal void Follow(string session)
    {
        (_started, _followed, _since) = (session, null, _clock.GetUtcNow());
        Tell(Starting, offered: null);
    }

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

        if (read.FirstOrDefault(r => Named(r, name)) is not { } row)
        {
            // why: an agent that came and went between two reads says the same as one that never came
            if (_followed is null && (_offered is not null || _clock.GetUtcNow() - _since >= Patience))
            {
                Tell(NotRunning, offered: null);
            }

            return;
        }

        if (!string.Equals(row.Ref, _followed, StringComparison.Ordinal))
        {
            Take(name, row);
        }
    }

    // why: once offered it stays offered, or a tap beside the keyboard would change the pane by itself
    private void Take(string name, SessionRowView row)
    {
        if (_followed is null && !string.Equals(row.Ref, _selected, StringComparison.Ordinal) && (_offered is not null || IsTypingThere))
        {
            Tell(Ready, row.Ref);
            return;
        }

        // why: under its old id it has not ended, so no picture of it stays
        _ = _sessions.RemoveAll(s => Named(s, name) && !string.Equals(s.Ref, row.Ref, StringComparison.Ordinal));
        (_selected, _first, _followed) = (row.Ref, null, row.Ref);
        Tell(string.Empty, offered: null);
    }

    // a person who taps the offered agent's pill has taken the offer
    private void Picked(string session)
    {
        if (string.Equals(_offered, session, StringComparison.Ordinal))
        {
            _followed = session;
            Tell(string.Empty, offered: null);
        }
    }

    private void Tell(string line, string? offered)
    {
        (_offered, StartedLine) = (offered, line);
        OnChanged(nameof(CanShowStarted));
        OnChanged(nameof(CanDismissStarted));
    }

    private static bool Named(SessionRowView s, string name) =>
        string.Equals(s.Host.Session, name, StringComparison.Ordinal) || string.Equals(s.Id, name, StringComparison.Ordinal);
}

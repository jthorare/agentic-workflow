using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Start;

namespace Aw.Sindri.Ui.Phone.LiveWall;

// The way to the start form, and the pane of a session just started: it is picked when a read has it, and stays picked while its row id changes.
internal sealed partial class PhoneWallViewModel
{
    // The tmux session's name, sindri-<actId>: the row's id until the agent writes its own, and its host's session before and after.
    private string? _started;
    private string? _followed;

    /// <summary>Gets or sets the way to the start form, or null where there is none.</summary>
    public StartOffer? Offer { get; set; }

    /// <inheritdoc />
    public object? Tools => Offer;

    /// <summary>Gets a value indicating whether the empty wall shows its button that starts an agent.</summary>
    public bool OffersStart => Offer is not null && string.Equals(Message, NoSessions, StringComparison.Ordinal);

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

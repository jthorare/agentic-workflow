namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The chat goes along to the next pull request (<see cref="ReviewChatViewModel"/>, continued; issue 2980). The session stays the same. Nothing is sent by the
/// move itself: the next message the person sends names the new pull request first, so a move costs no model turn.
/// </summary>
internal sealed partial class ReviewChatViewModel
{
    private readonly Dictionary<string, string> _subjects = new(StringComparer.Ordinal);   // session id to the pull request it last heard about
    private (string From, string To) _carry = (string.Empty, string.Empty);   // From: "owner/name#N" the chat comes from; To: the PR the move goes to

    /// <summary>"This chat came along from acme/api#2071. …"; empty when the chat is about the pull request on screen.</summary>
    public string AlongText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the chat came along and has not been told of this pull request yet.</summary>
    public bool CameAlong => AlongText.Length > 0;

    /// <summary>The page moves to the next pull request (<paramref name="to"/>): the chat of this one goes with it, and only to that pull request.</summary>
    internal void CarryToNext(string to) => _carry = (_sessions.ContainsKey(Key) ? Key : string.Empty, to);

    /// <summary>Leaves the chat where it came from: the pull request on screen gets its own.</summary>
    internal void LeaveBehind()
    {
        if (!CameAlong || !_sessions.Remove(Key))
        {
            return;
        }

        StopSocket();
        Terminal.Detach();
        (State, StatusText) = (ReviewChatState.Idle, Labels.ReviewChatIdle);
        ShowAlong();
    }

    // A pull request with a chat of its own keeps it. A bind for any other pull request drops the carry: the page went somewhere else first (#7613).
    private void TakeAlong()
    {
        var (from, to) = _carry;
        _carry = (string.Empty, string.Empty);
        if (to == Key && from.Length > 0 && !_sessions.ContainsKey(Key) && _sessions.TryGetValue(from, out var session))
        {
            _sessions[Key] = session;
        }
    }

    private void ShowAlong()
    {
        AlongText = _sessions.TryGetValue(Key, out var session) && _subjects.TryGetValue(session.Id, out var subject) && !string.Equals(subject, Key, StringComparison.Ordinal)
            ? Labels.ReviewChatAlong(subject, Key)
            : string.Empty;
        OnChanged(nameof(CameAlong));
    }

    private string WithSubject(string text) => CameAlong ? Labels.ReviewChatSubject(Key, _pullUrl) + "\n\n" + text : text;

    // key is the PR the send started on: the page can move while the paste is in flight (#7613).
    private void SubjectSaid(string key)
    {
        if (_sessions.TryGetValue(key, out var session))
        {
            _subjects[session.Id] = key;
        }

        ShowAlong();
    }
}

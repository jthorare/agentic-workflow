using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The reply id of the text that was sent last. The id stays while the reply may have arrived, so Sindri knows a second send of it.</summary>
internal sealed class CardReplyTry
{
    private string? _id;
    private string _text = string.Empty;
    private string _target = string.Empty;
    private bool _lost;
    private bool _refused;

    /// <summary>Gives a text its id: the one it was sent under, or a new one.</summary>
    /// <param name="text">The text.</param>
    /// <param name="target">Where it goes. An id never goes on to another agent.</param>
    /// <returns>The id.</returns>
    internal string For(string text, string target)
    {
        if (_id is null || !string.Equals(_text, text, StringComparison.Ordinal) || !string.Equals(_target, target, StringComparison.Ordinal))
        {
            (_id, _text, _target, _lost, _refused) = (Guid.NewGuid().ToString("D"), text, target, false, false);
        }

        // why: what a refusal said is about the send before this one
        _refused = false;
        return _id;
    }

    /// <summary>Whether nobody knows yet what became of an id.</summary>
    /// <param name="id">The id.</param>
    /// <returns>True when it is the one that is held.</returns>
    internal bool Holds(string id) => string.Equals(_id, id, StringComparison.Ordinal);

    /// <summary>The send ended without Sindri's answer.</summary>
    internal void Lost() => _lost = true;

    /// <summary>The send was refused. A refused first send never left. After a lost one, only a read can tell.</summary>
    internal void Refused()
    {
        if (_lost)
        {
            _refused = true;
        }
        else
        {
            _id = null;
        }
    }

    /// <summary>Sindri said what became of an id, so the same text is a new reply from now on.</summary>
    /// <param name="id">The id.</param>
    internal void Settle(string id) => _id = Holds(id) ? null : _id;

    /// <summary>Looks for the held id in what a read says.</summary>
    /// <param name="read">The read.</param>
    /// <returns>The text when it arrived, or null.</returns>
    internal string? Arrived(CardReplyDetailView read)
    {
        if (_id is not { } id)
        {
            return null;
        }

        var arrived = (read.Replies ?? []).Any(r => string.Equals(r.ReplyId, id, StringComparison.Ordinal));
        if (arrived || (_refused && !string.Equals(read.Reply?.PendingReplyId, id, StringComparison.Ordinal)))
        {
            _id = null;
        }

        return arrived ? _text : null;
    }
}

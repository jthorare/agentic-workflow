using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The reply id of the text that was sent last. The id stays while the reply may have arrived, so Sindri knows a second send of it.</summary>
internal sealed class CardReplyTry
{
    private string? _id;
    private string _text = string.Empty;
    private string _target = string.Empty;
    private bool _lost;

    /// <summary>Gives a text its id: the one it was sent under, or a new one.</summary>
    /// <param name="text">The text.</param>
    /// <param name="target">Where it goes. An id never goes on to another agent.</param>
    /// <returns>The id.</returns>
    internal string For(string text, string target)
    {
        if (_id is null || !string.Equals(_text, text, StringComparison.Ordinal) || !string.Equals(_target, target, StringComparison.Ordinal))
        {
            (_id, _text, _target, _lost) = (Guid.NewGuid().ToString("D"), text, target, false);
        }

        return _id;
    }

    /// <summary>Whether nobody knows yet what became of an id.</summary>
    /// <param name="id">The id.</param>
    /// <returns>True when it is the one that is held.</returns>
    internal bool Holds(string id) => string.Equals(_id, id, StringComparison.Ordinal);

    /// <summary>The send ended without Sindri's answer.</summary>
    internal void Lost() => _lost = true;

    /// <summary>The send was refused. A refused first send never left, so its id goes. A lost one may still land, so its id goes only when Sindri has ruled on it.</summary>
    /// <param name="ruled">Whether Sindri said that it never takes this id again.</param>
    // why: a rejection of the second send answers with its own reason, and only the tap after it hears of the ruling. That one tap more is the price of never sending twice.
    internal void Refused(bool ruled) => _id = _lost && !ruled ? _id : null;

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

        if (!(read.Replies ?? []).Any(r => string.Equals(r.ReplyId, id, StringComparison.Ordinal)))
        {
            return null;
        }

        _id = null;
        return _text;
    }
}

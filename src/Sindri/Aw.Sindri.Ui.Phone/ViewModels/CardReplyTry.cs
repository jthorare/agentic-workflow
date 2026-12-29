using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Retains every unresolved reply until Sindri reports its fate, even when another text is sent in between.</summary>
internal sealed class CardReplyTry
{
    /// <summary>The outcomes this phone knows beyond the first ones: a reply may wait for its agent.</summary>
    internal static readonly IReadOnlyList<string> Accepts = ["queued"];

    private readonly Dictionary<string, (string Text, string Target)> _pending = new(StringComparer.Ordinal);
    private string? _latest;
    private bool _retry;

    /// <summary>Gives a text its id: the one it was sent under, or a new one.</summary>
    /// <param name="text">The text.</param>
    /// <param name="target">Where it goes. An id never goes on to another agent.</param>
    /// <returns>The id.</returns>
    internal string For(string text, string target)
    {
        var previous = _pending.FirstOrDefault(pair => pair.Value.Equals((text, target))).Key;
        _retry = previous is not null;
        _latest = previous ?? Guid.NewGuid().ToString("D");
        _pending[_latest] = (text, target);
        return _latest;
    }

    /// <summary>The id of a try with this text whose fate isn't known, wherever it went.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The id, or null.</returns>
    internal string? Pending(string text) => _pending.FirstOrDefault(pair => string.Equals(pair.Value.Text, text, StringComparison.Ordinal)).Key;

    /// <summary>Puts back a try that the app was ended in the middle of.</summary>
    /// <param name="id">Its id.</param>
    /// <param name="text">What was sent.</param>
    /// <param name="target">The way it holds its id under.</param>
    internal void Restore(string id, string text, string target) => (_latest, _pending[id]) = (id, (text, target));

    /// <summary>The text that went under an id that still awaits a verdict.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The text, or null.</returns>
    internal string? Text(string id) => _pending.TryGetValue(id, out var sent) ? sent.Text : null;

    /// <summary>Whether the reply still awaits a verdict.</summary>
    /// <param name="id">The id.</param>
    /// <returns>True while it is unresolved.</returns>
    internal bool Holds(string id) => _pending.ContainsKey(id);

    /// <summary>The send was refused. A refused first send never left, so its id goes. A lost one may still land, so its id goes only when Sindri has ruled on it.</summary>
    /// <param name="ruled">Whether Sindri said that it never takes this id again.</param>
    // why: a rejection of the second send answers with its own reason, and only the tap after it hears of the ruling. That one tap more is the price of never sending twice.
    internal void Refused(bool ruled)
    {
        if ((!_retry || ruled) && _latest is { } id)
        {
            Settle(id);
        }
    }

    /// <summary>Sindri said what became of an id, so the same text is a new reply from now on.</summary>
    /// <param name="id">The id.</param>
    internal void Settle(string id) => _ = _pending.Remove(id);

    /// <summary>Retires all confirmed replies.</summary>
    /// <param name="read">The read.</param>
    /// <param name="draft">What stands in the box.</param>
    /// <returns>The text that arrived when it is the latest send or stands in the box again, or null.</returns>
    internal string? Arrived(CardReplyDetailView read, string draft) => Retire((read.Replies ?? []).Select(static r => r.ReplyId), draft);

    /// <summary>Retires the replies that Sindri holds for the agent. It has them, so the same text is a new reply from now on.</summary>
    /// <param name="held">What the read lists as waiting.</param>
    /// <param name="draft">What stands in the box.</param>
    /// <returns>The text it holds when it is the latest send or stands in the box again, or null.</returns>
    internal string? Waits(IReadOnlyList<CardReplyWaitingView> held, string draft) => Retire(held.Select(static w => w.ReplyId), draft);

    // why: an older lost text can be typed again, and once its id is gone the next tap would send it a second time
    private string? Retire(IEnumerable<string> ids, string draft)
    {
        string? found = null;
        foreach (var id in ids)
        {
            if (_pending.Remove(id, out var sent)
                && (string.Equals(id, _latest, StringComparison.Ordinal) || string.Equals(sent.Text, draft, StringComparison.Ordinal)))
            {
                found = string.Equals(found, draft, StringComparison.Ordinal) ? found : sent.Text;
            }
        }

        return found;
    }
}

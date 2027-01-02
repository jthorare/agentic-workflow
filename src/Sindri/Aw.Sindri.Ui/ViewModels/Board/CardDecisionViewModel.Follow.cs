using Aw.Sindri.Contracts.Home;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Which of the card's decisions is shown, and keeping it current (<see cref="CardDecisionViewModel"/>, continued).</summary>
internal sealed partial class CardDecisionViewModel
{
    private readonly Dictionary<string, string> _drafts = new(StringComparer.Ordinal);   // words typed for a decision that is not shown now
    private readonly Dictionary<string, Refused> _refused = new(StringComparer.Ordinal);   // by the decision the refused send was for
    private readonly HashSet<string> _passed = new(StringComparer.Ordinal);   // decisions read and not shown: no ask, or on the card's face
    private Uri? _url;
    private string? _card;
    private IReadOnlyList<string> _ids = [];
    private string? _id;
    private string _unread = string.Empty;
    private int _more;
    private int _reads;

    /// <summary>Why the last press did nothing, what became of a send, else why the decision couldn't be read, or empty.</summary>
    public string ErrorText
    {
        get
        {
            var lines = _refused.Where(r => string.Equals(r.Value.Card, _card, StringComparison.Ordinal))
                .Select(r => string.Equals(r.Key, _id, StringComparison.Ordinal) ? r.Value.Words : Labels.CardDecisionAbout(BoardText.Clean(r.Value.Question), r.Value.Words))
                .Prepend(_refusal)
                .Where(static line => line.Length > 0);
            var said = string.Join('\n', lines);
            return said.Length > 0 ? said : _unread;
        }
    }

    /// <summary>Says how many further decisions the card holds, or empty.</summary>
    public string MoreText => HasAsk && _more > 0 ? Labels.CardDecisionMore(_more) : string.Empty;

    /// <summary>True when more wait behind the shown one.</summary>
    public bool HasMore => MoreText.Length > 0;

    /// <summary>True when the shown decision can be answered here and it is the question this step of this run asks.</summary>
    /// <param name="run">The run of the question, or null.</param>
    /// <param name="node">The step that asks, or null.</param>
    /// <returns>Whether its buttons answer that question.</returns>
    internal bool Answers(string? run, string? node) => HasAsk && !HasCannot && run is not null
        && string.Equals(_ask?.Target.Run, run, StringComparison.Ordinal) && string.Equals(_ask?.Target.Node, node, StringComparison.Ordinal);

    /// <summary>Follows the panel's card: shows its first decision the card's face doesn't answer. What the last press did stays while the card does.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="card">The card in the panel, or null.</param>
    /// <param name="decisions">Its open decisions, in the server's order.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when the read is applied.</returns>
    internal async Task Follow(Uri? url, string? card, IReadOnlyList<string> decisions, CancellationToken cancellationToken)
    {
        if (!string.Equals(card, _card, StringComparison.Ordinal))
        {
            (_card, _refusal, _unread, DoneText) = (card, string.Empty, string.Empty, string.Empty);
            Take(id: null, more: 0);
        }
        else if (_id is not null && !decisions.Contains(_id, StringComparer.Ordinal))
        {
            Take(id: null, more: 0);
        }

        (_url, _ids) = (url, decisions);
        var asked = ++_reads;
        Redraw();
        if (url is not null)
        {
            await ReadFirst(url, decisions, asked, cancellationToken).ConfigureAwait(true);
        }
    }

    // why: a failed read keeps what is shown and says so; the next read of the board asks again
    private async Task ReadFirst(Uri url, IReadOnlyList<string> ids, int asked, CancellationToken cancellationToken)
    {
        // why: the decision being answered keeps its place, whatever sorts before it now, or typed words would go to another question
        var shown = _id;
        foreach (var id in ids.OrderByDescending(i => string.Equals(i, shown, StringComparison.Ordinal)))
        {
            var read = await api.HomeRow(url, id, cancellationToken).ConfigureAwait(true);
            if (asked != _reads)
            {
                return;
            }

            if (read.IsError)
            {
                _unread = Labels.CardDecisionUnread(read.Error);
                Redraw();
                return;
            }

            if (read.Value.Ask is { } ask && OnCardFace?.Invoke(ask.Target.Run) != true)
            {
                _unread = string.Empty;
                _ = _passed.Remove(id);
                Take(id, ids.Count(other => !string.Equals(other, id, StringComparison.Ordinal) && !_passed.Contains(other)));
                Show(ask);
                return;
            }

            _ = _passed.Add(id);
        }

        _unread = string.Empty;
        Take(id: null, more: 0);
        Redraw();
    }

    private void Take(string? id, int more)
    {
        _more = more;
        if (string.Equals(id, _id, StringComparison.Ordinal))
        {
            return;
        }

        if (_id is not null)
        {
            _drafts[_id] = Text;
        }

        (_id, _ask, _pending, _refusal, Moves) = (id, null, null, string.Empty, []);
        Text = id is null ? string.Empty : _drafts.GetValueOrDefault(id, string.Empty);
    }

    // the words went out, so they are not kept for the decision any more; words typed since are
    private void Forget(string id, string sent)
    {
        if (string.Equals(_drafts.GetValueOrDefault(id)?.Trim(), sent, StringComparison.Ordinal))
        {
            _ = _drafts.Remove(id);
        }

        if (string.Equals(id, _id, StringComparison.Ordinal) && string.Equals(Text.Trim(), sent, StringComparison.Ordinal))
        {
            Text = string.Empty;
        }
    }

    // a new pick answers what was said: about the shown decision, and about the ones the card no longer holds
    private void DropRefusals()
    {
        foreach (var id in _refused.Keys.Where(id => string.Equals(id, _id, StringComparison.Ordinal) || !_ids.Contains(id, StringComparer.Ordinal)).ToList())
        {
            _ = _refused.Remove(id);
        }
    }

    // A newer question, newer evidence, a moved card or a closed decision drops the pick: it was made about something else.
    private void Show(HomeAskView ask)
    {
        if (ask.Expect != _ask?.Expect || !string.Equals(ask.CannotAnswer, _ask?.CannotAnswer, StringComparison.Ordinal) || !ask.Effects.SequenceEqual(_ask?.Effects ?? []))
        {
            _pending = null;
            Moves = [.. ask.Effects.Select(MoveOf)];
        }

        _ask = ask;
        Redraw();
    }

    private sealed record Refused(string? Card, string Question, string Words);
}

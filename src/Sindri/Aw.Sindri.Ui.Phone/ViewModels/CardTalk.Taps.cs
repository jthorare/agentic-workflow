using System.Collections.ObjectModel;
using System.Globalization;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The drawn replies, and the words that stand at the one whose button was tapped.</summary>
internal sealed partial class CardTalk
{
    private readonly ObservableCollection<CardWaitingLine> _drawn = [];
    private readonly Dictionary<string, CardTap> _marks = new(StringComparer.Ordinal);
    private string? _note;

    // why: a tapped row keeps its place when its reply stops waiting, so nothing above the button moves
    private readonly Dictionary<string, (CardWaitingLine Line, int At)> _tapped = new(StringComparer.Ordinal);

    /// <summary>Gets what became of the last send or release, or null.</summary>
    public string? Note
    {
        get => _note;
        private set
        {
            // why: several lines write the note back as it is, which must not move a row's words to the top
            if (!string.Equals(_note, value, StringComparison.Ordinal))
            {
                (_note, TopNote) = (value, value);
                OnChanged(nameof(Note));
            }
        }
    }

    /// <summary>Gets the rows as the page draws them: the waiting replies, and the tapped ones that no longer wait.</summary>
    public IReadOnlyList<CardWaitingLine> Drawn => _drawn;

    /// <summary>Gets what "Release" is doing, and what came of it.</summary>
    public CardTap ReleaseTap { get; } = new();

    /// <summary>Gets the note that stands over the rows: the one that no tapped reply says.</summary>
    public string? TopNote { get; private set => Set(ref field, value); }

    private CardTap Mark(string id) => _marks.TryGetValue(id, out var mark) ? mark : _marks[id] = new CardTap();

    private void Tapped(string id)
    {
        for (var at = 0; at < _drawn.Count; at++)
        {
            if (Is(_drawn[at].Id, id))
            {
                _tapped[id] = (_drawn[at], at);
            }
        }
    }

    // The note of one reply: it is said at that reply's row, when a tap is what asked.
    private void Tell(string id, string note)
    {
        if (_tapped.ContainsKey(id))
        {
            SayAt(Mark(id), note);
        }
        else
        {
            Note = note;
        }
    }

    private void SayAt(CardTap tap, string note)
    {
        _note = note;
        tap.Say(note);
        OnChanged(nameof(Note));
    }

    // why: the next reply is on its way, so what was said about the earlier ones goes
    private void ForgetTaps()
    {
        foreach (var mark in _marks.Values.Append(ReleaseTap))
        {
            (mark.Gone, mark.Busy) = (false, false);
            mark.Say(words: null);
        }

        _tapped.Clear();
        Draw();
    }

    // why: a row that stays is not drawn again, so VoiceOver reads each sentence once
    private void Draw()
    {
        var now = _clock.GetUtcNow();
        _ = _answered.RemoveAll(a => a.Until <= now && !StaysListed(a.Entry.ReplyId));
        var (waited, drawn) = (_waiting.Count, _drawn.Count);
        List<CardWaitingLine> rows = [.. Listed.ToList().Select(Line)];
        foreach (var (id, (line, at)) in _tapped.OrderBy(static t => t.Value.At))
        {
            line.Tap.Gone = !rows.Exists(r => Is(r.Id, id));
            if (line.Tap.Gone)
            {
                rows.Insert(Math.Min(at, rows.Count), line);
            }
        }

        rows = [.. Numbered(rows)];
        _waiting.Follow([.. rows.Where(static r => !r.Tap.Gone)], Key);
        _drawn.Follow(rows, Key);
        if (_waiting.Count != waited)
        {
            OnChanged(nameof(Waiting));
        }

        if (_drawn.Count != drawn)
        {
            OnChanged(nameof(Drawn));
        }
    }

    private static string Key(CardWaitingLine l) => string.Create(CultureInfo.InvariantCulture, $"{l.Id}\n{l.Note}\n{l.Text}\n{l.From}\n{l.CanTakeBack}\n{l.Since}\n{l.Number}");
}

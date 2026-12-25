using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The released replies that stand beside the box, because it holds another text.</summary>
internal sealed partial class CardTalk
{
    private readonly List<string> _kept = [];
    private readonly HashSet<string> _shortened = new(StringComparer.Ordinal);
    private readonly HashSet<string> _foreign = new(StringComparer.Ordinal);

    /// <summary>Gets the released texts while the box holds another one, or null.</summary>
    public string? Kept => _kept.Count == 0 ? null : string.Join("\n\n", _kept);

    /// <summary>Gets the heading over them.</summary>
    public string KeptHead { get; private set => Set(ref field, value); } = CardLabels.Earlier;

    /// <summary>Gets the words of the button that copies them.</summary>
    public string CopyLabel { get; private set => Set(ref field, value); } = CardLabels.Copy;

    /// <summary>Gets what takes them off the page.</summary>
    public PhoneCommand Dismiss { get; }

    /// <summary>Says that the texts are on the clipboard.</summary>
    internal void Copied() => CopyLabel = CardLabels.Copied;

    /// <summary>Keeps a text beside the box, after the ones that stand there.</summary>
    /// <param name="text">The text.</param>
    internal void Keep(string text)
    {
        if (!_kept.Contains(text, StringComparer.Ordinal))
        {
            _kept.Add(text);
            KeptChanged();
        }
    }

    private void Unkeep(string text)
    {
        if (_kept.Remove(text))
        {
            KeptChanged();
        }
    }

    private void Drop()
    {
        _kept.Clear();
        KeptChanged();
    }

    private void KeptChanged()
    {
        CopyLabel = CardLabels.Copy;
        var cut = _kept.Exists(_shortened.Contains);
        KeptHead = _kept.Exists(_foreign.Contains)
            ? cut ? CardLabels.ForeignShortened : CardLabels.Foreign
            : cut ? CardLabels.EarlierShortened : CardLabels.Earlier;
        OnChanged(nameof(Kept));
    }

    // why: all this phone has of it is the start Sindri told, so it goes beside the box and says so
    private void Offer(CardReplyWaitingView entry)
    {
        var cut = IsCut(entry.Text);
        var text = CardReplyLine.Clean(entry.Text) + (cut ? "…" : string.Empty);
        if (cut)
        {
            _ = _shortened.Add(text);
        }

        if (!IsPhone(entry.From) && !Is(entry.From, "owner"))
        {
            _ = _foreign.Add(text);
        }

        Keep(text);
    }

    // Into the empty box, or beside what is typed there.
    private void GiveBack(string text, string id)
    {
        if (Draft.Length == 0)
        {
            Draft = text;
            _typedFor = _meant.GetValueOrDefault(id, string.Empty);
        }
        else if (!Is(Draft, text))
        {
            Keep(text);
        }
    }
}

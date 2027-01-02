using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Merges a card's pull request. It reads what a merge would merge now, and the yes is for exactly that: the same pull request, commit and base go out after
/// the owner check, whatever was read meanwhile. Sindri checks all of them again.
/// </summary>
internal sealed class CardMergeSheet : BoardSheet
{
    private readonly string _card;
    private (CardMergeView View, string Request)? _asked;

    internal CardMergeSheet(PhoneBoardCard card, BoardSheetPorts ports)
        : base("Merge pull request", ports)
    {
        (_card, Heading) = (card.Id, card.Title);
        Merge = new PhoneCommand(() => Busy(Send));
        Check = new PhoneCommand(Load);
    }

    public string Heading { get; }

    /// <summary>Gets what a merge would do, or null before it was read.</summary>
    public string? Question { get; private set => Set(ref field, value); }

    /// <summary>Gets why Sindri wouldn't merge it now, or null.</summary>
    public string? Blocker { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether a yes can be given.</summary>
    public bool CanMerge => _asked is { View.Blocker: null };

    /// <summary>Gets a value indicating whether it has to be read again before a merge.</summary>
    public bool CanCheck => IsIdle && !CanMerge && !IsMerged;

    public bool IsMerged { get; private set => Set(ref field, value); }

    public PhoneCommand Merge { get; }

    public PhoneCommand Check { get; }

    internal override Task Load() => Busy(Read);

    private async Task Read()
    {
        Show(asked: null);
        var read = await Api.GetCardMerge(Address, _card, CancellationToken.None).ConfigureAwait(true);
        if (read.IsError)
        {
            Problem = Explain(read.Error);
            return;
        }

        Show(read.Value);
    }

    private async Task Send()
    {
        // why: taken before the owner check, so that a read while the system asks can't change what the yes is for
        if (_asked is not { View.Blocker: null } asked)
        {
            return;
        }

        var (view, request) = asked;
        var head = view.Head.Length > 7 ? view.Head[..7] : view.Head;
        if (!await Confirmed(new WriteTarget($"{view.Pull} into {view.Base}", head, "Merge pull request")).ConfigureAwait(true))
        {
            return;
        }

        var unreviewed = string.Equals(view.Review, "none", StringComparison.Ordinal) || string.Equals(view.Review, "older", StringComparison.Ordinal);
        var body = new CardMergeBody(_card, view.Head, request, view.Pull, view.Base, unreviewed);
        var merged = await Send(() => Api.MergeBoardCard(Address, body, CancellationToken.None)).ConfigureAwait(true);
        Show(asked: null);
        if (merged is not null)
        {
            IsMerged = true;
            Note = merged.AlreadyMerged ? Labels.BoardAlreadyMerged : Labels.BoardMerged(merged.Pull);
        }
    }

    private void Show(CardMergeView? asked)
    {
        _asked = asked is null ? null : (asked, Guid.NewGuid().ToString("D"));
        (Question, Blocker) = (asked is null ? null : Labels.BoardMergeAsk(asked), asked?.Blocker);
        OnChanged(nameof(CanMerge));
        OnChanged(nameof(CanCheck));
    }
}

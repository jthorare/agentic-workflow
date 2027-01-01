using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>
/// Merges the pull request through the board card that holds it: Sindri merges cards. It reads what a merge would take now, and the yes is for exactly that
/// pull request, commit and base.
/// </summary>
internal sealed class ReviewMergeSheetViewModel : ReviewSheet
{
    private readonly ReviewTarget _target;
    private readonly Func<Task> _reload;
    private (string Card, CardMergeView View, string Request)? _asked;

    internal ReviewMergeSheetViewModel(PhoneTabContext context, ReviewTarget target, Action close, Func<Task> reload)
        : base(context, "Merge " + target.Ref, close)
    {
        (_target, _reload) = (target, reload);
        Merge = new PhoneCommand(() => Busy(Send));
        Check = new PhoneCommand(() => Busy(Read));
    }

    /// <summary>Gets what a merge would do, or null before it was read.</summary>
    public string? Question { get; private set => Set(ref field, value); }

    /// <summary>Gets why it can't be merged now, or null.</summary>
    public string? Blocker { get; private set => Set(ref field, value); }

    public bool CanMerge => IsReady && _asked is { View.Blocker: null };

    /// <summary>Gets a value indicating whether reading it again can help.</summary>
    public bool CanCheck => IsReady && !CanMerge && Said is null;

    public PhoneCommand Merge { get; }

    public PhoneCommand Check { get; }

    protected override bool IsDirty => false;

    protected override void Changed()
    {
        OnChanged(nameof(CanMerge));
        OnChanged(nameof(CanCheck));
    }

    private async Task Read()
    {
        Show(asked: null);
        var card = await FindCard().ConfigureAwait(true);
        if (card.IsError)
        {
            Problem = Failed(card.Error);
            return;
        }

        if (card.Value is not { Length: > 0 } id)
        {
            Blocker = "No board card holds this pull request, and Sindri merges through a card. Link it to a card, or merge it on GitHub.";
            return;
        }

        var read = await Context.Api.GetCardMerge(Context.Address(), id, CancellationToken.None).ConfigureAwait(true);
        if (read.IsError)
        {
            Problem = Failed(read.Error);
        }
        else if (!string.Equals(read.Value.Head, _target.Head, StringComparison.OrdinalIgnoreCase))
        {
            Blocker = "The branch has a commit that this page doesn't show. Close this, tap Reload and look at it first.";
        }
        else
        {
            Show((id, read.Value, Guid.NewGuid().ToString("D")));
        }
    }

    private async Task<Result<string>> FindCard()
    {
        var boards = await Context.Api.ListBoards(Context.Address(), CancellationToken.None).ConfigureAwait(true);
        if (boards.IsError)
        {
            return boards.Error;
        }

        Error? failed = null;
        foreach (var board in boards.Value.Boards ?? [])
        {
            var read = await Context.Api.GetBoard(Context.Address(), board.Id, CancellationToken.None).ConfigureAwait(true);
            if (read.IsError)
            {
                failed = read.Error;
            }
            else if (CardIn(read.Value) is { } card)
            {
                return card;
            }
        }

        // why: "no card holds it" is only true when every board was read
        return failed is { } error ? error : string.Empty;
    }

    private string? CardIn(BoardsView read) => (read.Board?.Cards ?? [])
        .FirstOrDefault(c => string.Equals(c.Card.PrimaryPr, _target.Ref, StringComparison.OrdinalIgnoreCase))?.Card.Id;

    private async Task Send()
    {
        // why: taken before the owner check, so that nothing meanwhile changes what the yes is for
        if (_asked is not { View.Blocker: null } asked)
        {
            return;
        }

        var (card, view, request) = asked;
        if (!await Confirmed(new WriteTarget($"{view.Pull} into {view.Base}", ReviewWords.Short(view.Head), "Merge pull request")).ConfigureAwait(true))
        {
            return;
        }

        var isUnreviewed = string.Equals(view.Review, "none", StringComparison.Ordinal) || string.Equals(view.Review, "older", StringComparison.Ordinal);
        var body = new CardMergeBody(card, view.Head, request, view.Pull, view.Base, isUnreviewed);
        var merged = await Context.Api.MergeBoardCard(Context.Address(), body, CancellationToken.None).ConfigureAwait(true);
        if (merged.IsError)
        {
            // why: the question stays up with its id, so that a second tap after a lost answer is the same merge
            Problem = Failed(merged.Error);
            return;
        }

        Show(asked: null);
        Said = merged.Value.AlreadyMerged ? Labels.BoardAlreadyMerged : Labels.BoardMerged(merged.Value.Pull);
        await _reload().ConfigureAwait(true);
    }

    private void Show((string Card, CardMergeView View, string Request)? asked)
    {
        _asked = asked;
        (Question, Blocker) = (asked is { } a ? Labels.BoardMergeAsk(a.View) : null, asked?.View.Blocker);
        Changed();
    }
}

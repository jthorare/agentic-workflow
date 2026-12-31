using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

internal sealed partial class BoardCardViewModel
{
    private static readonly string[] _mergeProps = [nameof(IsAskingMerge), nameof(MergeQuestion), nameof(CanConfirmMerge), nameof(ShowMergeButton)];

    private bool Merging { get; set; }

    /// <summary>What the card asks about before it merges; null when it asks nothing.</summary>
    internal CardMergeView? AskedMerge { get; private set; }

    // the pull request a confirmed press merged: the board's stored record may still call it open until the next read from GitHub
    private string? _mergedPull;

    public bool ShowMergeButton => HasPr && !IsPrOnly && !IsDoneColumn && AskedMerge is null && !string.Equals(_pr?.Pr, _mergedPull, StringComparison.OrdinalIgnoreCase);

    public bool IsAskingMerge => AskedMerge is not null;

    public string MergeQuestion => AskedMerge is not { } asked ? string.Empty : asked.Blocker ?? Labels.BoardMergeAsk(asked);

    public bool CanConfirmMerge => AskedMerge is { Blocker: null } && !Merging;

    private (string? Pr, DateTimeOffset? At) _askedAbout;

    internal void AskMerge(CardMergeView? asked)
    {
        _askedAbout = (_pr?.Pr, _pr?.UpdatedAt);
        (AskedMerge, Merging) = (asked, false);
        QuickActionStatusText = string.Empty;
        MergeChanged();
    }

    /// <summary>The press that was asked about, once; null when there is none to send.</summary>
    internal CardMergeView? TakeMerge()
    {
        if (!CanConfirmMerge)
        {
            return null;
        }

        Merging = true;
        MergeChanged();
        return AskedMerge;
    }

    internal void EndMerge(string said)
    {
        AskMerge(asked: null);
        QuickActionStatusText = said;
    }

    /// <summary>The server answered that it merged.</summary>
    internal void Merged(string pull, bool already)
    {
        _mergedPull = pull;
        EndMerge(already ? Labels.BoardAlreadyMerged : Labels.BoardMerged(pull));
    }

    // why: the card carries no head or base, so any change of its pull request drops the question; the server checks all three again
    private void DropStaleMerge()
    {
        if (AskedMerge is not null && _askedAbout != (_pr?.Pr, _pr?.UpdatedAt))
        {
            (AskedMerge, Merging) = (null, false);
            MergeChanged();
        }
    }

    private void MergeChanged()
    {
        foreach (var name in _mergeProps)
        {
            OnChanged(name);
        }
    }
}

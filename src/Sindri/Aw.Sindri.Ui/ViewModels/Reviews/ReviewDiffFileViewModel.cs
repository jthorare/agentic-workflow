using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One file of the diff (review page spec §6.2, §16): its status, its note (a rename, a deleted, binary or too-large file) and its hunks.</summary>
internal sealed class ReviewDiffFileViewModel : ObservableObject
{
    private readonly string? _patch;
    private readonly ReviewDiffFileView _file;
    private List<ReviewDiffHunkViewModel>? _hunks;

    internal ReviewDiffFileViewModel(ReviewDiffFileView file)
    {
        (_file, Path, Status, Note, Url, _patch) = (file, file.Path, file.Status, file.Note ?? string.Empty, file.Url, file.Patch);
        Stat = Labels.ReviewStat(file.Additions, file.Deletions);
        (ShowName, OpenName) = (Labels.ReviewShowFor(file.Path), Labels.ReviewOpenFileFor(file.Path));
        var deleted = string.Equals(file.Omitted, "deleted", StringComparison.Ordinal);
        (IsContentsHidden, HasShow) = (deleted, deleted);
        HasOpenOnGitHub = file.Omitted is { } omitted && !string.Equals(omitted, "deleted", StringComparison.Ordinal);
        // why: a deleted file shows no rows until Show, so it costs the budget nothing
        DiffLines = IsContentsHidden ? 0 : LinesOf(_patch);
        (FoldName, ViewedName) = (Labels.ReviewFoldFileName(file.Path, folded: false), Labels.ReviewViewedFileName(file.Path));
    }

    /// <summary>True once the file's patch was read into hunks.</summary>
    internal bool IsParsed => _hunks is not null;

    /// <summary>The stamp of the file's diff: a Viewed mark made on another stamp no longer holds (#5525 R2).</summary>
    internal string Fingerprint => field ??= ReviewFileFingerprint.Of(_file);

    /// <summary>How many lines the file's patch holds: what it costs to open (<see cref="ReviewAutoFold"/>).</summary>
    internal int DiffLines { get; }

    /// <summary>True while the file's card shows only its header. Starts true for a Viewed file and for the files past the big-diff budget.</summary>
    public bool IsFolded
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            OnChanged(nameof(IsFolded));
            OnChanged(nameof(IsOpen));
            OnChanged(nameof(FoldGlyph));
            OnChanged(nameof(FoldName));
        }
    }

    /// <summary>True when the file's lines show.</summary>
    public bool IsOpen => !IsFolded;

    /// <summary>"▾" open, "▸" folded.</summary>
    public string FoldGlyph => IsFolded ? Labels.FoldFolded : Labels.FoldOpen;

    /// <summary>The fold button's screen-reader name: "Fold src/A.cs" or "Unfold src/A.cs".</summary>
    public string FoldName { get; private set; }

    /// <summary>True when the viewer marked the file Viewed. Marking it folds the card. Clearing the mark leaves the card as it is, so clearing a folder never opens a wall of files.</summary>
    public bool IsViewed
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            OnChanged(nameof(IsViewed));
            if (value)
            {
                IsFolded = true;
            }
        }
    }

    /// <summary>"2 threads"; empty without one.</summary>
    public string ThreadsNote { get; internal set => Set(ref field, value); } = string.Empty;

    /// <summary>How many findings of a review sit in this file ("2 findings"), said on its header so a folded file hides none; empty for none.</summary>
    public string FindingsNote { get; internal set => Set(ref field, value); } = string.Empty;

    /// <summary>"Viewed", the box's words.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string ViewedText => Labels.ReviewViewed;
#pragma warning restore CA1822, MA0041

    /// <summary>The Viewed box's screen-reader name.</summary>
    public string ViewedName { get; }

    /// <summary>Sets the start state without a change notice: the diff reads it before it draws.</summary>
    /// <param name="viewed">Whether the viewer already marked the file Viewed.</param>
    /// <param name="folded">Whether the card starts folded.</param>
    internal void Start(bool viewed, bool folded)
    {
        // why: nothing listens yet, so no row is rebuilt for these changes
        IsViewed = viewed;
        IsFolded = folded;
    }

    private static int LinesOf(string? patch)
    {
        if (string.IsNullOrEmpty(patch))
        {
            return 0;
        }

        var lines = 1;
        foreach (var c in patch)
        {
            if (c == '\n')
            {
                lines++;
            }
        }

        return lines;
    }

    /// <summary>The file's path.</summary>
    public string Path { get; }

    /// <summary>added, modified, renamed or deleted.</summary>
    public string Status { get; }

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>"Show", the button's words.</summary>
    public string ShowText => Labels.ReviewDiffShow;
#pragma warning restore CA1822, MA0041

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>"Open on GitHub ↗", the button's words.</summary>
    public string OpenText => Labels.ReviewOpenOnGitHubArrow;
#pragma warning restore CA1822, MA0041

    /// <summary>The Show button's screen-reader name: "Show src/X.cs".</summary>
    public string ShowName { get; }

    /// <summary>The Open on GitHub button's screen-reader name.</summary>
    public string OpenName { get; }

    /// <summary>"+4 −1".</summary>
    public string Stat { get; }

    /// <summary>The note above the patch; empty for none.</summary>
    public string Note { get; }

    /// <summary>True while a deleted file's contents are held back; <see cref="Show"/> reveals them.</summary>
    public bool IsContentsHidden { get; private set => Set(ref field, value); }

    /// <summary>True when the note has a Show button (a deleted file whose contents are hidden).</summary>
    public bool HasShow { get; private set => Set(ref field, value); }

    /// <summary>True when the note has an Open on GitHub button (a binary or too-large file).</summary>
    public bool HasOpenOnGitHub { get; }

    /// <summary>The file on GitHub.</summary>
    public string Url { get; }

    /// <summary>
    /// The hunks shown: none while the contents are hidden or the patch is left out. The patch is read here the first time, so a file costs a parse only when its lines
    /// are shown (#3802): ask <see cref="IsFolded"/> first where a folded file must stay unread.
    /// </summary>
    public IReadOnlyList<ReviewDiffHunkViewModel> Hunks => IsContentsHidden || HasOpenOnGitHub || _patch is null ? [] : (_hunks ??= ReviewPatch.Hunks(_patch, Path));

    /// <summary>Show on a deleted file: reveals its hunks.</summary>
    internal void Show()
    {
        IsContentsHidden = false;
        HasShow = false;
        OnChanged(nameof(Hunks));
    }
}

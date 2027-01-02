using System.Globalization;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One review thread (#2980): where it stands, its comments and whether it is open. The same one draws at its line and in the conversation panel.</summary>
internal sealed class ReviewThreadViewModel : ObservableObject
{
    private bool? _chosen;

    internal ReviewThreadViewModel(ReviewThreadView thread, TimeZoneInfo zone)
    {
        Id = thread.Id;
        Update(thread, zone);
    }

    public string Id { get; }

    /// <summary>The file, or null for a review body or a top-level comment.</summary>
    public string? Path { get; private set; }

    public int? Line { get; private set; }

    public bool IsResolved { get; private set; }

    public bool IsOutdated { get; private set; }

    /// <summary>Whether <see cref="Line"/> counts in the old file: a comment on a removed line.</summary>
    public bool IsOldSide { get; private set; }

    public IReadOnlyList<ReviewThreadCommentViewModel> Comments { get; private set; } = [];

    /// <summary>"src/a.cs:12", "src/a.cs" or "Pull request".</summary>
    public string Where => Path is not { Length: > 0 } path ? Labels.ReviewThreadOnPull
        : Line is { } line ? string.Create(CultureInfo.InvariantCulture, $"{path}:{line}{(IsOldSide ? Labels.ReviewThreadOldLine : string.Empty)}") : path;

    /// <summary>"Resolved", "Outdated", both, or empty.</summary>
    public string StateText => Labels.ReviewThreadState(IsResolved, IsOutdated);

    public bool HasState => StateText.Length > 0;

    /// <summary>A resolved thread starts folded to one line; the person's own choice holds after that.</summary>
    public bool IsExpanded => _chosen ?? !IsResolved;

    public bool IsFolded => !IsExpanded;

    /// <summary>What the header's press does now.</summary>
    public string ToggleText => IsExpanded ? Labels.ReviewThreadHide : Labels.ReviewThreadShow;

    /// <summary>The folded line: who began it and how many comments it holds.</summary>
    public string Summary => Labels.ReviewThreadSummary(Comments.Count > 0 ? Comments[0].Author : string.Empty, Comments.Count);

    /// <summary>Whether it stands under a line of the diff: an outdated thread's line is an old one, so it stands in the list only.</summary>
    internal bool HasLine => !IsOutdated && Path is { Length: > 0 } && Line is not null;

    /// <summary>The header's screen-reader name.</summary>
    public string AutomationName => Labels.ReviewThreadName(Where, StateText, Summary);

    internal void Toggle()
    {
        _chosen = !IsExpanded;
        OnChanged(nameof(IsExpanded));
        OnChanged(nameof(IsFolded));
        OnChanged(nameof(ToggleText));
    }

    /// <summary>Takes a newer read of the same thread; what the person chose stays.</summary>
    internal void Update(ReviewThreadView thread, TimeZoneInfo zone)
    {
        (Path, Line, IsResolved, IsOutdated) = (thread.Path, thread.Line, thread.Resolved, thread.Outdated);
        IsOldSide = thread.OldSide;
        Comments = [.. thread.Comments.Select(c => new ReviewThreadCommentViewModel(c.Author, c.Body, Labels.ReviewThreadWhen(TimeZoneInfo.ConvertTime(c.At, zone))))];
        foreach (var name in _read)
        {
            OnChanged(name);
        }
    }

    private static readonly string[] _read = [nameof(Where), nameof(IsResolved), nameof(IsOutdated), nameof(Comments), nameof(StateText), nameof(HasState), nameof(IsExpanded), nameof(IsFolded), nameof(Summary), nameof(ToggleText), nameof(AutomationName)];
}

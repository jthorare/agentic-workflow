using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The Reviews page (<see cref="ReviewsPageViewModel"/>, continued): the sidebar with its two entries and the queue of the entry picked, grouped by repo. The viewer's repo order, folds, hidden repos
/// and last pick are local preferences (<see cref="UiPreferences"/>), so they survive a restart; the PRs themselves are what Sindri served.
/// </summary>
internal sealed partial class ReviewsPageViewModel
{
    private readonly Dictionary<string, ReviewRepoViewModel> _repos = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _order = [];
    private HashSet<string> _folded = new(StringComparer.Ordinal);
    private HashSet<string> _hidden = new(StringComparer.Ordinal);
    private Dictionary<string, string> _seen = new(StringComparer.Ordinal);   // "owner/name#N" to the head the viewer last opened (#5525 R2)

#pragma warning disable MA0041 // why: the view reads these fixed words through x:Static, which needs public members
    /// <summary>The sidebar's heading.</summary>
    public static string SidebarHeading => Labels.ReviewsSidebarHeading;

    /// <summary>The sidebar's screen-reader name.</summary>
    public static string SidebarName => Labels.ReviewsSidebarName;

    /// <summary>The repo menu's Move to Top.</summary>
    public static string MenuTopText => Labels.ReviewsMenuTop;

    /// <summary>The repo menu's Move Up.</summary>
    public static string MenuUpText => Labels.ReviewsMenuUp;

    /// <summary>The repo menu's Move Down.</summary>
    public static string MenuDownText => Labels.ReviewsMenuDown;

    /// <summary>The repo menu's Reset Repo Order.</summary>
    public static string MenuResetText => Labels.ReviewsMenuReset;

    /// <summary>The repo menu's Hide Repo.</summary>
    public static string MenuHideText => Labels.ReviewsMenuHide;

    /// <summary>The tooltip of a hidden repo's button.</summary>
    public static string ShowRepoTip => Labels.ReviewsShowRepoTip;
#pragma warning restore MA0041

    /// <summary>The sidebar: Needs My Review, then My PRs.</summary>
    public IReadOnlyList<ReviewBoardEntryViewModel> Boards { get; } = [new(ReviewBoard.NeedsMyReview), new(ReviewBoard.MyPrs)];

    /// <summary>The repo headings of the picked entry, in the viewer's order. A hidden repo is not here.</summary>
    public ObservableCollection<ReviewRepoViewModel> Repos { get; } = [];

    /// <summary>The repos the viewer hid from the picked entry, A to Z; each has a button that shows it again.</summary>
    public ObservableCollection<string> HiddenRepos { get; } = [];

    /// <summary>True when the sidebar and the queue show: there is at least one PR in the list.</summary>
    public bool ShowQueue => Groups.Count > 0;

    /// <summary>The picked entry's words when it holds no PR ("Nothing asks for your review."); empty when it holds some.</summary>
    public string BoardEmptyText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the picked entry holds no PR but the other does.</summary>
    public bool ShowBoardEmpty => BoardEmptyText.Length > 0;

    /// <summary>True when at least one repo is hidden.</summary>
    public bool HasHiddenRepos => HiddenRepos.Count > 0;

    /// <summary>"1 hidden repo" or "3 hidden repos".</summary>
    public string HiddenText => Labels.ReviewsHiddenRepos(HiddenRepos.Count);

    /// <summary>The entry whose queue shows.</summary>
    internal ReviewBoard SelectedBoard { get; private set; } = ReviewBoard.NeedsMyReview;

    /// <summary>Reads the stored board pick, repo order, folds and hidden repos, and draws the queue with them.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when they are applied.</returns>
    internal async Task Restore(CancellationToken cancellationToken)
    {
        if (_preferences is null)
        {
            return;
        }

        UiPreferences stored;
        try
        {
            stored = await _preferences.Load(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;   // the defaults stand: Needs My Review, A to Z, nothing folded or hidden
        }

        SelectedBoard = string.Equals(stored.ReviewsBoard, UiPreferences.ReviewsMine, StringComparison.Ordinal) ? ReviewBoard.MyPrs : ReviewBoard.NeedsMyReview;
        _order = stored.ReviewsRepoOrder ?? [];
        _folded = new HashSet<string>(stored.ReviewsFoldedRepos ?? [], StringComparer.Ordinal);
        _hidden = new HashSet<string>(stored.ReviewsHiddenRepos ?? [], StringComparer.Ordinal);
        _seen = new Dictionary<string, string>(stored.ReviewsSeenHeads ?? new Dictionary<string, string>(StringComparer.Ordinal), StringComparer.Ordinal);
        RestoreSearches(stored.ReviewsSearches);
        RebuildQueue();
    }

    /// <summary>Shows the queue of one sidebar entry and remembers the pick.</summary>
    /// <param name="board">The entry.</param>
    /// <returns>A task that completes when the pick is written.</returns>
    internal Task SelectBoard(ReviewBoard board)
    {
        if (SelectedBoard == board)
        {
            SearchText = string.Empty;
            return Task.CompletedTask;
        }

        SearchText = string.Empty;

        SelectedBoard = board;
        RebuildQueue();
        var key = board == ReviewBoard.MyPrs ? UiPreferences.ReviewsMine : UiPreferences.ReviewsNeeds;
        return Remember(p => p with { ReviewsBoard = key });
    }

    /// <summary>Folds the heading or opens it again, for the picked entry, and remembers it.</summary>
    /// <param name="repo">The heading.</param>
    /// <returns>A task that completes when the fold is written.</returns>
    internal Task ToggleFold(ReviewRepoViewModel repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var key = FoldKey(repo.Repo);
        var folded = _folded.Add(key);
        if (!folded)
        {
            _ = _folded.Remove(key);
        }

        repo.Show(repo.Count, folded);
        return Remember(p => p with { ReviewsFoldedRepos = Toggle(p.ReviewsFoldedRepos, key, folded) });
    }

    /// <summary>Hides the repo from both entries and remembers it.</summary>
    /// <param name="repo">The repo (owner/name).</param>
    /// <returns>A task that completes when it is written.</returns>
    internal Task HideRepo(string repo)
    {
        _ = _hidden.Add(repo);
        RebuildQueue();
        return Remember(p => p with { ReviewsHiddenRepos = Toggle(p.ReviewsHiddenRepos, repo, on: true) });
    }

    /// <summary>Shows a hidden repo again, at the place its order gives it.</summary>
    /// <param name="repo">The repo (owner/name).</param>
    /// <returns>A task that completes when it is written.</returns>
    internal Task UnhideRepo(string repo)
    {
        _ = _hidden.Remove(repo);
        RebuildQueue();
        return Remember(p => p with { ReviewsHiddenRepos = Toggle(p.ReviewsHiddenRepos, repo, on: false) });
    }

    /// <summary>Puts the repo first.</summary>
    /// <param name="repo">The repo (owner/name).</param>
    /// <returns>A task that completes when the order is written.</returns>
    internal Task MoveToTop(string repo) => Reorder(repo, arranged => ReviewRepoOrder.ToTop(arranged, repo));

    /// <summary>Moves the repo above the repo shown before it.</summary>
    /// <param name="repo">The repo (owner/name).</param>
    /// <returns>A task that completes when the order is written.</returns>
    internal Task MoveUp(string repo) => Reorder(repo, arranged => ReviewRepoOrder.Up(arranged, repo, IsShown));

    /// <summary>Moves the repo below the repo shown after it.</summary>
    /// <param name="repo">The repo (owner/name).</param>
    /// <returns>A task that completes when the order is written.</returns>
    internal Task MoveDown(string repo) => Reorder(repo, arranged => ReviewRepoOrder.Down(arranged, repo, IsShown));

    /// <summary>A heading was dragged onto another: the dragged repo takes that place.</summary>
    /// <param name="repo">The repo that was dragged.</param>
    /// <param name="target">The repo whose heading it was dropped on.</param>
    /// <returns>A task that completes when the order is written.</returns>
    internal Task MoveOnto(string repo, string target) => Reorder(repo, arranged => ReviewRepoOrder.Onto(arranged, repo, target));

    /// <summary>Forgets the viewer's order: every repo is A to Z again. Folds and hidden repos stay.</summary>
    /// <returns>A task that completes when it is written.</returns>
    internal Task ResetOrder()
    {
        _order = [];
        RebuildQueue();
        return Remember(p => p with { ReviewsRepoOrder = [] });
    }

    private string FoldKey(string repo) => (SelectedBoard == ReviewBoard.MyPrs ? UiPreferences.ReviewsMine : UiPreferences.ReviewsNeeds) + "|" + repo;

    private bool IsShown(string repo) => !_hidden.Contains(repo);

    private IEnumerable<ReviewRowViewModel> PicksRows()
    {
        if (IsSearching)
        {
            return AllRows().Where(r => ReviewQuery.Matches(r, SearchText, _login));
        }

        var group = Groups.FirstOrDefault(g => g.IsWaiting == (SelectedBoard == ReviewBoard.NeedsMyReview));
        return group?.Sections.SelectMany(static s => s.Rows) ?? [];
    }

    private Task Reorder(string repo, Func<IReadOnlyList<string>, IReadOnlyList<string>> move)
    {
        var rows = PicksRows().ToList();
        var arranged = ReviewRepoOrder.Arrange(rows.Select(static r => r.Repo), _order);
        var moved = move(arranged);
        if (moved.SequenceEqual(arranged, StringComparer.Ordinal))
        {
            return Task.CompletedTask;
        }

        var whole = ReviewRepoOrder.Arrange(Groups.SelectMany(static g => g.Sections).SelectMany(static s => s.Rows).Select(static r => r.Repo), _order);
        _order = ReviewRepoOrder.Keep(ReviewRepoOrder.Place(whole, moved), _order);
        RebuildQueue(stays: repo);
        var kept = _order;
        return Remember(p => p with { ReviewsRepoOrder = kept });
    }

    // The sidebar counts and the picked entry's repo headings, from the groups as served: reuses the heading and row objects so a refresh leaves a fold and the focus where they were.
    private void RebuildQueue(string? stays = null)
    {
        var waiting = Groups.FirstOrDefault(static g => g.IsWaiting);
        var mine = Groups.FirstOrDefault(static g => !g.IsWaiting);
        Boards[0].Count = ShownCount(waiting);
        Boards[1].Count = ShownCount(mine);
        Boards[0].IsSelected = !IsSearching && SelectedBoard == ReviewBoard.NeedsMyReview;
        Boards[1].IsSelected = !IsSearching && SelectedBoard == ReviewBoard.MyPrs;

        var rows = PicksRows().ToList();
        var byRepo = rows.GroupBy(static r => r.Repo, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.ToList(), StringComparer.Ordinal);
        var arranged = ReviewRepoOrder.Arrange(byRepo.Keys, _order);
        var shown = new List<ReviewRepoViewModel>();
        foreach (var repo in arranged.Where(r => !_hidden.Contains(r)))
        {
            var key = FoldKey(repo);
            if (!_repos.TryGetValue(key, out var heading))
            {
                heading = new ReviewRepoViewModel(repo);
                _repos[key] = heading;
            }

            Patch.To(heading.Rows, byRepo[repo]);
            heading.Show(byRepo[repo].Count, !IsSearching && _folded.Contains(key), FlagUpdated(byRepo[repo]));
            shown.Add(heading);
        }

        // the heading that was moved keeps its controls, so keyboard focus stays on it
        Patch.To(Repos, shown, stays is not null && _repos.TryGetValue(FoldKey(stays), out var held) ? held : null);
        Patch.To(HiddenRepos, [.. _hidden.Order(StringComparer.OrdinalIgnoreCase)]);
        BoardEmptyText = Groups.Count > 0 && rows.Count == 0 ? EmptyQueueText() : string.Empty;
        CountSearches();
        OnChanged(nameof(ShowBoardEmpty));
        OnChanged(nameof(ShowQueue));
        OnChanged(nameof(HasHiddenRepos));
        OnChanged(nameof(HiddenText));
    }

    private string EmptyQueueText()
    {
        if (IsSearching)
        {
            return Labels.ReviewsNoMatch(SearchText.Trim());
        }

        return SelectedBoard == ReviewBoard.NeedsMyReview ? Labels.ReviewsBoardNeedsEmpty : Labels.ReviewsBoardMineEmpty;
    }

    // A sidebar count matches the queue the entry shows, so the rows of hidden repos are left out.
    private int ShownCount(ReviewGroupViewModel? group) => group?.Sections.SelectMany(static s => s.Rows).Count(r => !_hidden.Contains(r.Repo)) ?? 0;

    private Task Remember(Func<UiPreferences, UiPreferences> change) => _preferences?.Update(change) ?? Task.CompletedTask;

    // A list with the entry in it (on) or without it, each entry once.
    private static string[] Toggle(IReadOnlyList<string>? list, string entry, bool on)
    {
        var without = (list ?? []).Where(e => !string.Equals(e, entry, StringComparison.Ordinal));
        return on ? [.. without, entry] : [.. without];
    }
}

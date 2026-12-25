namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The review page's Viewed marks and its "opened" notice (<see cref="ReviewPageViewModel"/>, continued; #5525 R2). The marks are the viewer's own, kept with the other UI preferences.</summary>
internal sealed partial class ReviewPageViewModel
{
    private readonly Preferences? _preferences;

    private Platform.ReviewDraftPrefs? _storedDraft;

    // True when the stored marks of the shown PR could not be read: the page shows none, so it must not write its empty set over them.
    private bool _viewedUnread;

    /// <summary>The page showed a PR as it is now: the Reviews list stops flagging that head as updated. Not raised for a cached page, which may be behind.</summary>
    internal event EventHandler<ReviewOpenedEventArgs>? Opened;

    /// <summary>A click in the tree: the file opens, scrolls into view and takes focus.</summary>
    /// <param name="path">The file's path.</param>
    internal void RevealFile(string path)
    {
        if (Diff.RevealFile(path))
        {
            Focus = new ReviewFocus(ReviewFocusRegion.FileNote, path);
        }
    }

    private string PullKey => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{_repo}#{_number}");

    // The stamps of the files the viewer marked Viewed on this PR; null when there are none or the file can't be read (the marks are a convenience).
    private async Task<IReadOnlyDictionary<string, string>?> StoredViewed(CancellationToken cancellationToken)
    {
        if (_preferences is null)
        {
            return null;
        }

        _storedDraft = null;   // why: a failed read must not leave the last PR's draft here
        try
        {
            // why: a mark toggled a moment ago may still wait in the write queue
            await _preferences.Flush().ConfigureAwait(true);
            var stored = await _preferences.Load(cancellationToken).ConfigureAwait(true);
            _viewedUnread = false;
            _storedDraft = stored.ReviewsDrafts?.GetValueOrDefault(PullKey);
            return stored.ReviewsViewed is { } all && all.TryGetValue(PullKey, out var marks) ? marks : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _viewedUnread = true;
            return null;
        }
    }

    // Keeps the marks of this PR as they stand now, newest PR last; a PR with none leaves the file.
    private void RememberViewed()
    {
        if (_viewedUnread)
        {
            return;
        }

        var key = PullKey;
        var stamps = Diff.ViewedStamps();
        var shown = Diff.Groups.SelectMany(static g => g.Files).Select(static f => f.Path).ToHashSet(StringComparer.Ordinal);
        _ = _preferences?.Update(p => p with { ReviewsViewed = WithMarks(p.ReviewsViewed, key, stamps, shown) });
    }

    // The marks of files this diff does not list (a capped diff, a file a later push dropped) stay as they were, so a toggle never deletes them.
    private static Dictionary<string, IReadOnlyDictionary<string, string>> WithMarks(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? all, string key, Dictionary<string, string> stamps, HashSet<string> shown)
    {
        var next = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        IReadOnlyDictionary<string, string>? before = null;
        foreach (var (k, v) in all ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal))
        {
            if (string.Equals(k, key, StringComparison.Ordinal))
            {
                before = v;
            }
            else
            {
                next[k] = v;
            }
        }

        var merged = new Dictionary<string, string>(stamps, StringComparer.Ordinal);
        foreach (var (path, stamp) in before ?? new Dictionary<string, string>(StringComparer.Ordinal))
        {
            if (!shown.Contains(path))
            {
                merged[path] = stamp;
            }
        }

        if (merged.Count > 0)
        {
            next[key] = merged;
        }

        return next;
    }
}

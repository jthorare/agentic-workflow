namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The review page's Viewed marks and its "opened" notice (<see cref="ReviewPageViewModel"/>, continued; #5525 R2). The marks are the viewer's own, kept with the other UI preferences.</summary>
internal sealed partial class ReviewPageViewModel
{
    private readonly Preferences? _preferences;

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

        try
        {
            var stored = await _preferences.Load(cancellationToken).ConfigureAwait(true);
            return stored.ReviewsViewed is { } all && all.TryGetValue(PullKey, out var marks) ? marks : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Keeps the marks of this PR as they stand now, newest PR last; a PR with none leaves the file.
    private void RememberViewed()
    {
        var key = PullKey;
        var stamps = Diff.ViewedStamps();
        _ = _preferences?.Update(p => p with { ReviewsViewed = WithMarks(p.ReviewsViewed, key, stamps) });
    }

    private static Dictionary<string, IReadOnlyDictionary<string, string>> WithMarks(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? all, string key, Dictionary<string, string> stamps)
    {
        var next = new Dictionary<string, IReadOnlyDictionary<string, string>>(all ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal), StringComparer.Ordinal);
        _ = next.Remove(key);
        if (stamps.Count > 0)
        {
            next[key] = stamps;
        }

        return next;
    }
}

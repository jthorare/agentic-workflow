namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews queue's updated flags (<see cref="ReviewsPageViewModel"/>, continued; #5525 R2): the head the viewer last opened per PR, kept as a UI preference.</summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>The review page showed a PR at this head: the PR is not flagged updated until its head moves again. A PR the viewer never opened is never flagged.</summary>
    /// <param name="repo">owner/name.</param>
    /// <param name="number">The PR number.</param>
    /// <param name="headSha">The head commit the page showed.</param>
    /// <returns>A task that completes when the head is written.</returns>
    internal Task MarkSeen(string repo, int number, string headSha)
    {
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{repo}#{number}");
        if (string.IsNullOrWhiteSpace(headSha) || (_seen.TryGetValue(key, out var was) && string.Equals(was, headSha, StringComparison.Ordinal)))
        {
            return Task.CompletedTask;
        }

        _ = _seen.Remove(key);
        _seen[key] = headSha;
        RebuildQueue();
        return Remember(p => p with { ReviewsSeenHeads = WithSeen(p.ReviewsSeenHeads, key, headSha) });
    }

    // True when the viewer opened this PR before and its head has moved since.
    private bool IsUpdated(ReviewRowViewModel row) =>
        row.HeadSha is { Length: > 0 } head && _seen.TryGetValue(row.Ref, out var seen) && !string.Equals(seen, head, StringComparison.Ordinal);

    // Shows or clears each row's dot; how many rows have one.
    private int FlagUpdated(List<ReviewRowViewModel> rows)
    {
        foreach (var row in rows)
        {
            row.ShowUpdated(IsUpdated(row));
        }

        return rows.Count(static r => r.IsUpdated);
    }

    internal static Dictionary<string, string> WithSeen(IReadOnlyDictionary<string, string>? all, string key, string head)
    {
        // why: a rebuilt dictionary lists its entries in the order added, so the key opened last is the newest; Remove then add would reuse its old slot
        var next = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in all ?? new Dictionary<string, string>(StringComparer.Ordinal))
        {
            if (!string.Equals(k, key, StringComparison.Ordinal))
            {
                next[k] = v;
            }
        }

        next[key] = head;
        return next;
    }
}

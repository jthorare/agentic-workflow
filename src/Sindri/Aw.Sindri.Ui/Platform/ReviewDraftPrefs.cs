namespace Aw.Sindri.Ui.Platform;

/// <summary>A review not sent yet (issue 3099): the person's words, and the id of a send that had no answer, so that it is never posted twice.</summary>
/// <param name="Body">The review's text.</param>
/// <param name="Comments">The line comments.</param>
/// <param name="Send">The id of a send without an answer; null when there is none.</param>
/// <param name="Sent">What that send held.</param>
internal sealed record ReviewDraftPrefs(string Body, IReadOnlyList<ReviewDraftCommentPrefs> Comments, string? Send = null, string? Sent = null)
{
    /// <summary>The most PRs with a draft kept (the oldest go first).</summary>
    internal const int MaxPulls = 50;

    public bool Equals(ReviewDraftPrefs? other) =>
        other is not null && string.Equals(Body, other.Body, StringComparison.Ordinal) && Comments.SequenceEqual(other.Comments)
        && string.Equals(Send, other.Send, StringComparison.Ordinal) && string.Equals(Sent, other.Sent, StringComparison.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Body, Comments.Count, Send);

    /// <summary>The drafts with <paramref name="pull"/>'s set to <paramref name="draft"/> (newest last), or gone when it is null.</summary>
    internal static Dictionary<string, ReviewDraftPrefs> With(IReadOnlyDictionary<string, ReviewDraftPrefs>? all, string pull, ReviewDraftPrefs? draft)
    {
        var next = (all ?? new Dictionary<string, ReviewDraftPrefs>(StringComparer.Ordinal)).Where(e => !string.Equals(e.Key, pull, StringComparison.Ordinal)).ToList();
        if (draft is not null)
        {
            next.Add(new KeyValuePair<string, ReviewDraftPrefs>(pull, draft));
        }

        return next.TakeLast(MaxPulls).ToDictionary(static e => e.Key, static e => e.Value, StringComparer.Ordinal);
    }

    /// <summary>True when both hold the same drafts.</summary>
    internal static bool Same(IReadOnlyDictionary<string, ReviewDraftPrefs>? a, IReadOnlyDictionary<string, ReviewDraftPrefs>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a ?? new Dictionary<string, ReviewDraftPrefs>(StringComparer.Ordinal)).All(e => b is not null && b.TryGetValue(e.Key, out var draft) && e.Value.Equals(draft));
}

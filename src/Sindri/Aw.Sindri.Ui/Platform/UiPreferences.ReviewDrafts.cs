namespace Aw.Sindri.Ui.Platform;

/// <summary>The unsent reviews (<see cref="UiPreferences"/>, continued).</summary>
internal sealed partial record UiPreferences
{
    /// <summary>Per pull request ("owner/name#N"), the review that is not sent yet; the newest last. Null reads as none.</summary>
    public IReadOnlyDictionary<string, ReviewDraftPrefs>? ReviewsDrafts { get; init; }

    /// <summary>These preferences with <paramref name="pull"/>'s draft set, or gone when it is null.</summary>
    internal UiPreferences WithReviewDraft(string pull, ReviewDraftPrefs? draft)
    {
        var next = (ReviewsDrafts ?? new Dictionary<string, ReviewDraftPrefs>(StringComparer.Ordinal))
            .Where(e => !string.Equals(e.Key, pull, StringComparison.Ordinal))
            .ToList();
        if (draft is not null)
        {
            next.Add(new(pull, draft));
        }

        return this with { ReviewsDrafts = next.TakeLast(ReviewDraftPrefs.MaxPulls).ToDictionary(static e => e.Key, static e => e.Value, StringComparer.Ordinal) };
    }

    // why: Clamped() builds a new record through the constructor, which does not carry this property
    private UiPreferences WithClampedDrafts(IReadOnlyDictionary<string, ReviewDraftPrefs>? drafts) => this with
    {
        ReviewsDrafts = drafts?.Where(static e => !string.IsNullOrWhiteSpace(e.Key) && e.Value is { Body: not null }).TakeLast(ReviewDraftPrefs.MaxPulls).ToDictionary(static e => e.Key, static e => e.Value, StringComparer.Ordinal),
    };

    private bool SameDrafts(UiPreferences other) =>
        (ReviewsDrafts?.Count ?? 0) == (other.ReviewsDrafts?.Count ?? 0)
        && (ReviewsDrafts ?? new Dictionary<string, ReviewDraftPrefs>(StringComparer.Ordinal)).All(e => other.ReviewsDrafts is { } theirs && theirs.TryGetValue(e.Key, out var draft) && draft == e.Value);
}

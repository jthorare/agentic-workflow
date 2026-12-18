namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One open-PR radar bucket (boards spec D14): why a PR counts as left behind, as words and an icon, so the bucket never reads by colour alone.</summary>
/// <param name="Key">The bucket as served ("ready_merge").</param>
/// <param name="Label">Its words ("Ready to merge").</param>
/// <param name="Glyph">Its icon.</param>
/// <param name="Tone">The chip colour that goes with it.</param>
internal sealed record BoardBucket(string Key, string Label, StateGlyph Glyph, BoardTone Tone)
{
    /// <summary>The buckets, in the order the strip and a card name them.</summary>
    internal static IReadOnlyList<BoardBucket> All { get; } =
    [
        new("ready_merge", Labels.BoardBucketReady, StateGlyph.Ok, BoardTone.Ok),
        new("review_waiting", Labels.BoardBucketReview, StateGlyph.Stale, BoardTone.Waiting),
        new("ci_failing_idle", Labels.BoardBucketCi, StateGlyph.Down, BoardTone.Error),
        new("conflicts_idle", Labels.BoardBucketConflicts, StateGlyph.Warning, BoardTone.Error),
        new("stale_idle", Labels.BoardBucketStale, StateGlyph.Stale, BoardTone.Neutral),
    ];

    /// <summary>The bucket a served radar word names.</summary>
    /// <param name="radar">The word, or null when the PR isn't left behind.</param>
    /// <returns>The bucket; null for no word. A word this build doesn't know is a bucket named by the word itself.</returns>
    internal static BoardBucket? Of(string? radar) =>
        string.IsNullOrEmpty(radar) ? null : All.FirstOrDefault(b => string.Equals(b.Key, radar, StringComparison.Ordinal)) ?? new BoardBucket(radar, radar, StateGlyph.Warning, BoardTone.Neutral);
}

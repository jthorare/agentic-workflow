using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.Platform;

/// <summary>A review not sent yet (issue 3099): the person's words, and every try of a send that had no answer, so that it is never posted twice.</summary>
/// <param name="Body">The review's text.</param>
/// <param name="Comments">The line comments; null when there is none. Optional, because a draft stored before there were comments has none.</param>
/// <param name="Tries">What was sent under one id without an answer, oldest first; null when there is none.</param>
internal sealed record ReviewDraftPrefs(string Body, IReadOnlyList<ReviewDraftCommentPrefs>? Comments = null, IReadOnlyList<ReviewSend>? Tries = null)
{
    /// <summary>The most PRs with a draft kept (the oldest go first).</summary>
    internal const int MaxPulls = 50;

    private static readonly ReviewCommentSend[] _none = [];

    public bool Equals(ReviewDraftPrefs? other) =>
        other is not null && string.Equals(Body, other.Body, StringComparison.Ordinal)
        && (Comments ?? []).SequenceEqual(other.Comments ?? [])
        && SameTries(Tries, other.Tries);

    public override int GetHashCode() => HashCode.Combine(Body, Comments?.Count ?? 0, Tries?.Count ?? 0);

    /// <summary>The drafts with <paramref name="pull"/>'s set to <paramref name="draft"/> (newest last), or gone when it is null.</summary>
    internal static Dictionary<string, ReviewDraftPrefs> With(IReadOnlyDictionary<string, ReviewDraftPrefs>? all, string pull, ReviewDraftPrefs? draft) =>
        UiPreferences.WithNewest(all, pull, draft).TakeLast(MaxPulls).ToDictionary(static e => e.Key, static e => e.Value, StringComparer.Ordinal);

    private static bool SameTries(IReadOnlyList<ReviewSend>? a, IReadOnlyList<ReviewSend>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a ?? []).Zip(b ?? []).All(static t => SameTry(t.First, t.Second));

    private static bool SameTry(ReviewSend a, ReviewSend b) => a with { Comments = _none } == b with { Comments = _none } && a.Comments.SequenceEqual(b.Comments);
}

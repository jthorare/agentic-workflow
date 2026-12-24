using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// Reads an explicit clean bot verdict off a reading (issue 5222, D1). It counts only a review from an allowlisted bot account id,
/// submitted on the head, not dismissed, whose whole body matches a clean format. Green checks, resolved threads, silence, a
/// matching login or display name, or clean words quoted inside a longer warning never count. A later review or comment from
/// the same bot that isn't clean contradicts it.
/// </summary>
public static class BugbotVerdict
{
    private static readonly TimeSpan _matchTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>Finds the clean verdict, or the hold that says why there is none.</summary>
    /// <param name="policy">The policy.</param>
    /// <param name="observation">The reading.</param>
    /// <returns>The evidence of a clean verdict, or a hold; exactly one is non-null.</returns>
    public static (BotVerdictEvidence? Clean, ReadinessHold? Hold) Evaluate(ReadinessPolicy policy, ObservedPull observation)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(observation);
        if (policy.BotAccountIds.Count == 0 || policy.CleanFormats.Count == 0)
        {
            return (null, ReadinessHolds.For("BOT-POLICY-UNCONFIGURED", "no bot account or clean format is configured"));
        }

        var reviews = observation.Reviews
            .Where(r => FromBot(policy, r.Author) && !IsState(r, "DISMISSED") && !IsState(r, "PENDING"))
            .OrderBy(r => r.SubmittedAt).ThenBy(r => r.ReviewKey).ToList();
        var head = observation.Target.Head;
        var clean = reviews.LastOrDefault(r => IsClean(policy, r.Body) && string.Equals(r.Commit, head, StringComparison.Ordinal));
        if (clean is null)
        {
            var old = reviews.Exists(r => IsClean(policy, r.Body));
            return (null, ReadinessHolds.For(old ? "BOT-VERDICT-OLD-COMMIT" : "BOT-VERDICT-MISSING", old ? "the bot's clean verdict is on an older commit" : "no clean verdict from the bot on this head"));
        }

        return Contradicted(policy, observation, reviews, clean)
            ? (null, ReadinessHolds.For("BOT-VERDICT-CONTRADICTED", "the bot wrote something that isn't clean after its clean verdict"))
            : (new BotVerdictEvidence(clean.ReviewKey, clean.Url, clean.Author.AccountId, head, clean.SubmittedAt, clean.BodyDigest, policy.Revision), null);
    }

    private static bool Contradicted(ReadinessPolicy policy, ObservedPull observation, List<ObservedPullReview> reviews, ObservedPullReview clean)
    {
        var after = clean.SubmittedAt ?? DateTimeOffset.MinValue;
        var laterReview = reviews.Exists(r => r.ReviewKey != clean.ReviewKey && (r.SubmittedAt ?? DateTimeOffset.MinValue) >= after && !IsClean(policy, r.Body));
        var laterComment = observation.Comments.Any(c => FromBot(policy, c.Author) && c.CreatedAt >= after && !IsClean(policy, c.Body));
        return laterReview || laterComment;
    }

    private static bool FromBot(ReadinessPolicy policy, ObservedPullActor author) =>
        author.IsBot && author.AccountId > 0 && policy.BotAccountIds.Contains(author.AccountId);

    private static bool IsState(ObservedPullReview review, string state) => string.Equals(review.State, state, StringComparison.Ordinal);

    // why: the whole trimmed body must be the match, so clean words quoted inside a longer warning never count, anchored or not
    private static bool IsClean(ReadinessPolicy policy, string body)
    {
        var text = body.Trim();
        return text.Length > 0 && policy.CleanFormats.Any(format => WholeMatch(text, format));
    }

    // why: a format that runs past its time limit proves nothing, so it is not clean (and Decide never throws)
    private static bool WholeMatch(string text, string format)
    {
        try
        {
            var match = Regex.Match(text, format, RegexOptions.CultureInvariant, _matchTimeout);
            return match.Success && match.Index == 0 && match.Length == text.Length;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}

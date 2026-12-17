using System.Text.Json;
using Aw.Meta.Core.Watch;

namespace Aw.Meta.Core.Github;

/// <content>What people said on a pull request: its reviews and its conversation comments.</content>
public static partial class GhJson
{
    // reviewDecision and the newest submitted review of latestReviews; null when the output holds no latestReviews (the poll did not ask).
    private static PrReview? Review(JsonElement item)
    {
        if (!item.TryGetProperty("latestReviews", out var reviews) || reviews.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        // A loop, not MaxBy: MaxBy over value tuples throws on an empty list, and a pull request can carry a decision with no submitted review.
        (JsonElement Review, DateTimeOffset At)? newest = null;
        foreach (var review in reviews.EnumerateArray().Where(static review => review.ValueKind == JsonValueKind.Object))
        {
            if (Time(review, "submittedAt") is { } at && (newest is not { } seen || at > seen.At))
            {
                newest = (review, at);
            }
        }

        return newest is { } found
            ? new PrReview(Text(item, "reviewDecision"), Child(found.Review, "author") is { } author ? Text(author, "login") : null, Text(found.Review, "state"), found.At)
            : new PrReview(Text(item, "reviewDecision"), Author: null, State: null, At: null);
    }
}

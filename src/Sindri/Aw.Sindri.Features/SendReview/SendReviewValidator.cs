using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.SendReview;

/// <summary>The shape of a review to send (issue 3099): a PR, a full head sha, a GUID for the press, and something to say unless it approves.</summary>
internal sealed class SendReviewValidator : IValidator<SendReviewRequest>
{
    internal const int MaxText = 20_000;
    internal const int MaxComments = 100;
    private const int MaxPath = 500;

    public Result<Unit> Validate(SendReviewRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return (PlaceProblem(value) ?? TextProblem(value)) is { } problem ? SindriErrors.InvalidInput.With(problem) : Unit.Value;
    }

    private static string? PlaceProblem(SendReviewRequest value) =>
        !new ReviewPullRef(value.Owner, value.Repo, value.Number).IsValid ? "the owner and repo follow GitHub's name rules, and the number is 1 or more"
        : value.Head is not { Length: 40 } head || !ReviewPullRef.IsSha(head) ? "the head is 40 hex digits"
        : !Guid.TryParseExact(value.Send, "D", out _) ? "send is a GUID"
        : value.Verdict is not ("approve" or "request-changes" or "comment") ? "the verdict is approve, request-changes or comment"
        : null;

    private static string? TextProblem(SendReviewRequest value)
    {
        var comments = value.Comments ?? [];
        if (value.Body?.Length > MaxText || comments.Count > MaxComments)
        {
            return $"the text is at most {MaxText} characters, with at most {MaxComments} comments";
        }

        if (comments.Any(static c => !Sound(c)))
        {
            return $"each comment has a file, a line of 1 or more and 1 to {MaxText} characters";
        }

        return !string.Equals(value.Verdict, "approve", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(value.Body) && comments.Count == 0
            ? "write something, or comment on a line"
            : null;
    }

    private static bool Sound(SendReviewComment comment) =>
        comment is { Line: >= 1, Path: { Length: > 0 and <= MaxPath }, Body.Length: <= MaxText } && !string.IsNullOrWhiteSpace(comment.Body) && !comment.Path.Any(char.IsControl);
}

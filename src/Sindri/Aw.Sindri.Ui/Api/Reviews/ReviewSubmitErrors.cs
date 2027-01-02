using Aw.Kernel;
using Aw.Sindri.Contracts.Reviews;

namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>Error code constants and user-facing classification for POST /sindri/reviews/{owner}/{repo}/{number}/submit (SND-REVIEW-011..015).</summary>
internal static class ReviewSubmitErrors
{
    /// <summary>SND-REVIEW-011: the PR head moved since the reviewer read it.</summary>
    internal const string HeadMoved = "SND-REVIEW-011";

    /// <summary>SND-REVIEW-012: invalid head SHA, verdict, or empty required body.</summary>
    internal const string Invalid = "SND-REVIEW-012";

    /// <summary>SND-REVIEW-013: the review body held text that looks like a secret.</summary>
    internal const string SecretRefused = "SND-REVIEW-013";

    /// <summary>SND-REVIEW-014: GitHub rejected the review submission (for example, approving your own PR).</summary>
    internal const string Rejected = "SND-REVIEW-014";

    /// <summary>SND-REVIEW-015: GitHub did not answer, so delivery is uncertain.</summary>
    internal const string Unavailable = "SND-REVIEW-015";

    /// <summary>True when <paramref name="error"/> means the PR has newer commits (keep the reviewer's draft and reload).</summary>
    internal static bool IsHeadMoved(Error error) => string.Equals(error.Code, HeadMoved, StringComparison.Ordinal);

    /// <summary>True when <paramref name="error"/> means the review text looked like a secret and was refused.</summary>
    internal static bool IsSecretRefused(Error error) => string.Equals(error.Code, SecretRefused, StringComparison.Ordinal);

    /// <summary>True when <paramref name="error"/> means GitHub rejected the review (HTTP 422).</summary>
    internal static bool IsRejected(Error error) => string.Equals(error.Code, Rejected, StringComparison.Ordinal);

    /// <summary>True when <paramref name="error"/> means GitHub did not answer (uncertain delivery).</summary>
    internal static bool IsUnavailable(Error error) => string.Equals(error.Code, Unavailable, StringComparison.Ordinal);

    /// <summary>Maps a submit-review API result so SND-REVIEW-011..015 carry consistent user-facing messages while keeping their catalogue codes.</summary>
    internal static Result<SubmitPullReviewResult> Map(Result<SubmitPullReviewResult> result) =>
        result.IsError && IsSubmitError(result.Error)
            ? result.Error with { Message = Describe(result.Error) }
            : result;

    private static bool IsSubmitError(Error error) =>
        IsHeadMoved(error)
        || string.Equals(error.Code, Invalid, StringComparison.Ordinal)
        || IsSecretRefused(error)
        || IsRejected(error)
        || IsUnavailable(error);

    /// <summary>Plain-language guidance for a submit-review error code, falling back to <see cref="Error.Message"/>.</summary>
    internal static string Describe(Error error) => error.Code switch
    {
        HeadMoved => "New commits were pushed. Reload the pull request before submitting; your draft is kept.",
        Invalid => string.IsNullOrWhiteSpace(error.Message) ? "Check the review verdict and body before submitting." : error.Message,
        SecretRefused => "Your review text looks like it contains a secret or token. Remove it before submitting.",
        Rejected => string.IsNullOrWhiteSpace(error.Message)
            ? "GitHub refused this review (for example, you cannot approve your own pull request)."
            : error.Message,
        Unavailable => "GitHub did not answer. Check the pull request before retrying; retrying with the same draft is safe.",
        _ => error.Message,
    };
}

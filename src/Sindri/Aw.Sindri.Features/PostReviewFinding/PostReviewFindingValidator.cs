using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.PostReviewFinding;

/// <summary>A 40-digit head, a file and a line of 1 or more, a comment within GitHub's limit, and the finding it comes from (only hashed, so of any length).</summary>
internal sealed class PostReviewFindingValidator : IValidator<PostReviewFindingRequest>
{
    private const int MaxText = 65536;   // GitHub's limit for a comment

    public Result<Unit> Validate(PostReviewFindingRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Problem(value) is { } problem ? SindriErrors.InvalidInput.With(problem) : Unit.Value;
    }

    private static string? Problem(PostReviewFindingRequest value) =>
        string.IsNullOrWhiteSpace(value.Text) || value.Text.Length > MaxText ? $"the comment is 1 to {MaxText} characters"
        : value.Head is not { Length: 40 } head || !head.All(char.IsAsciiHexDigit) ? "the head is 40 hex digits"
        : value.Number < 1 || value.Line < 1 || string.IsNullOrWhiteSpace(value.Path) ? "a comment needs its pull request, its file and a line of 1 or more"
        : string.IsNullOrWhiteSpace(value.Finding) ? "the finding it comes from is missing"
        : null;
}

using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.PostReviewFinding;

/// <summary>A 40-digit head, a file and a line of 1 or more, 1 to 2,000 characters to post, and the finding they come from.</summary>
internal sealed class PostReviewFindingValidator : IValidator<PostReviewFindingRequest>
{
    private const int MaxText = 2000;

    public Result<Unit> Validate(PostReviewFindingRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Problem(value) is { } problem ? SindriErrors.InvalidInput.With(problem) : Unit.Value;
    }

    private static string? Problem(PostReviewFindingRequest value) =>
        string.IsNullOrWhiteSpace(value.Text) || value.Text.Length > MaxText ? $"the comment is 1 to {MaxText} characters"
        : value.Head is not { Length: 40 } head || !head.All(char.IsAsciiHexDigit) ? "the head is 40 hex digits"
        : value.Number < 1 || value.Line < 1 || string.IsNullOrWhiteSpace(value.Path) ? "a comment needs its pull request, its file and a line of 1 or more"
        : string.IsNullOrWhiteSpace(value.Finding) || value.Finding.Length > MaxText ? "the finding it comes from is missing or too long"
        : null;
}

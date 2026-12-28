using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.RunReviewAction;

/// <summary>The shape of a custom review action (#5525 R3): a script of 1 to 2,000 characters, a repo and branches that hold no control character, a web address.</summary>
internal sealed class RunReviewActionValidator : IValidator<RunReviewActionRequest>
{
    internal const int MaxCommand = 2000;
    private const int MaxValue = 500;

    public Result<Unit> Validate(RunReviewActionRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Problem(value) is { } problem ? SindriErrors.InvalidInput.With(problem) : Unit.Value;
    }

    private static string? Problem(RunReviewActionRequest value) =>
        string.IsNullOrWhiteSpace(value.Command) || value.Command.Length > MaxCommand ? $"the command is 1 to {MaxCommand} characters"
        : value.Number < 1 ? "the PR number is 1 or more"
        : PlaceProblem(value);

    private static string? PlaceProblem(RunReviewActionRequest value) =>
        !new ReviewPullRef(value.Owner, value.Repo, value.Number).IsValid ? "the owner and repo follow GitHub's name rules"
        : !Plain(value.Head) || !Plain(value.Base) ? $"the head and base are 1 to {MaxValue} characters with no control character"
        : !Uri.TryCreate(value.Url, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https") || value.Url.Length > MaxValue ? "the url is an http or https address"
        : null;

    private static bool Plain(string text) => !string.IsNullOrEmpty(text) && text.Length <= MaxValue && !text.Any(char.IsControl);
}

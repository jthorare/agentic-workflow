using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.RerunReviewChecks;

/// <summary>A PR and a full head sha.</summary>
internal sealed class RerunReviewChecksValidator : IValidator<RerunReviewChecksRequest>
{
    public Result<Unit> Validate(RerunReviewChecksRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ReviewPullRef(value.Owner, value.Repo, value.Number).IsValid && value.Head is { Length: 40 } head && ReviewPullRef.IsSha(head)
            ? Unit.Value
            : SindriErrors.InvalidInput.With("the owner and repo follow GitHub's name rules, the number is 1 or more and the head is 40 hex digits");
    }
}

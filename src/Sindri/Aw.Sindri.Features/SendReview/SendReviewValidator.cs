using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.SendReview;

internal sealed class SendReviewValidator : IValidator<SendReviewRequest>
{
    public Result<Unit> Validate(SendReviewRequest value) => Unit.Value;
}

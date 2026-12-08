using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Meta.Features.LaneModel;

internal sealed class LaneModelValidator : IValidator<LaneModelRequest>
{
    public Result<Unit> Validate(LaneModelRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        throw new NotSupportedException("red: the lane-model validator is not written yet");
    }
}

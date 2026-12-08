using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Meta.Features.LaneModel;

/// <summary>Moves a live Claude lane to another Claude model with /model, in its own pane, keeping its context.</summary>
internal sealed class LaneModelService : IService<LaneModelRequest, LaneModelResponse>
{
    public ValueTask<Result<LaneModelResponse>> Handle(LaneModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        throw new NotSupportedException("red: lane-model is not written yet");
    }
}

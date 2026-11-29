using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Meta.Features.HookCosts;

/// <summary>Reports the hook cost records per provider and hook, then runs the budget check and adds what it found.</summary>
internal sealed class HookCostsService : IService<HookCostsRequest, HookCostsResponse>
{
    public ValueTask<Result<HookCostsResponse>> Handle(HookCostsRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("red: the hook cost report is not built yet");
}

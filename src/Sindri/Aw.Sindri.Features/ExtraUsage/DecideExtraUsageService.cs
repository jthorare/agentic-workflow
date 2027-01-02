using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.ExtraUsage;

internal sealed class DecideExtraUsageService : IService<DecideExtraUsageRequest, ExtraUsageRow>
{
    public ValueTask<Result<ExtraUsageRow>> Handle(DecideExtraUsageRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}

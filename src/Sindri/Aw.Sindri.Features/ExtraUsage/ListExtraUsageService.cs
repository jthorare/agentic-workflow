using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.ExtraUsage;

internal sealed class ListExtraUsageService : IService<ListExtraUsageRequest, ExtraUsageList>
{
    public ValueTask<Result<ExtraUsageList>> Handle(ListExtraUsageRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}

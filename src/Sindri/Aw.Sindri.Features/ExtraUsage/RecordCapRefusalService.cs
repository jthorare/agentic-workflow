using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Billing;

namespace Aw.Sindri.Features.ExtraUsage;

internal sealed class RecordCapRefusalService : IService<RecordCapRefusalRequest, ExtraUsageAsk>
{
    public ValueTask<Result<ExtraUsageAsk>> Handle(RecordCapRefusalRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}

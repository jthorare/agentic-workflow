using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.MarkHomeRowDone;

/// <summary>A stub until the write is built (home spec §5.4, #3031): marks a Home row done or undoes it.</summary>
internal sealed class MarkHomeRowDoneService : IService<MarkHomeRowDoneRequest, MarkHomeRowDoneResponse>
{
    public ValueTask<Result<MarkHomeRowDoneResponse>> Handle(MarkHomeRowDoneRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("MarkHomeRowDone is not built yet: Home PR-1 (#3031)");
}

using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.SnoozeHomeRow;

/// <summary>A stub until the write is built (home spec §5.3, #3030): snoozes a Home row.</summary>
internal sealed class SnoozeHomeRowService : IService<SnoozeHomeRowRequest, SnoozeHomeRowResponse>
{
    public ValueTask<Result<SnoozeHomeRowResponse>> Handle(SnoozeHomeRowRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("SnoozeHomeRow is not built yet: Home PR-3 (#3030)");
}

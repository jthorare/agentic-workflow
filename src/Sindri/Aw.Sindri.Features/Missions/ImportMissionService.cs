using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.Missions;

internal sealed class ImportMissionService : IService<ImportMissionRequest, MissionImported>
{
    public ValueTask<Result<MissionImported>> Handle(ImportMissionRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

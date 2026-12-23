using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Features.Missions;

internal sealed class ImportMissionService(IMissionPlanReader reader, IMissionStore store) : IService<ImportMissionRequest, MissionImported>
{
    public async ValueTask<Result<MissionImported>> Handle(ImportMissionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var read = reader.Read(request.PlanFiles, request.RepoFiles, request.SharedFiles);
        if (read.IsError)
        {
            return read.Error;
        }

        var checkedPlan = MissionRules.Check(read.Value, request.PlanFiles);
        if (checkedPlan.IsError)
        {
            return checkedPlan.Error;
        }

        var plan = checkedPlan.Value;
        var added = await store.Add(request.Repo, plan, cancellationToken).ConfigureAwait(false);
        if (added.IsError)
        {
            return added.Error;
        }

        return new MissionImported(
            added.Value,
            WaveRules.Waves([.. plan.Stages.Select(static s => new StageDeps(s.Id, s.Deps))]),
            [.. plan.Stages.Select(static s => new Card(s.Id))]);
    }
}

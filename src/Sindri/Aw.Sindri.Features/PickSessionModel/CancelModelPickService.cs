using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.ModelPicks;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.PickSessionModel;

/// <summary>Takes a waiting pick back, so the step's agent goes on.</summary>
/// <param name="snapshot">The live sessions.</param>
/// <param name="picks">Reads the pick that is left.</param>
/// <param name="files">Holds the request.</param>
/// <param name="callers">The caller: the owner only.</param>
internal sealed class CancelModelPickService(ISessionSnapshot snapshot, SessionPicks picks, ILaunchFiles files, ICallerContextAccessor callers)
    : IService<CancelModelPickRequest, SessionModelPick>
{
    public async ValueTask<Result<SessionModelPick>> Handle(CancelModelPickRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "picking a step's agent") is { } refusal)
        {
            return refusal;
        }

        var launch = SessionPicks.LaunchOf(snapshot, request.Ref);
        if (launch.IsError)
        {
            return launch.Error;
        }

        files.CancelSwitch(launch.Value);
        return await picks.Of(launch.Value, cancellationToken).ConfigureAwait(false);
    }
}

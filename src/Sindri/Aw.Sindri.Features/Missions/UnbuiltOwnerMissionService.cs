using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>
/// The stub of a write that is the owner's: it refuses every agent session with SND-MISSION-013, and the owner with SND-MISSION-020. The check stands in the service because the
/// authorization table gives agent sessions the owner's commands; W26 keeps it.
/// </summary>
internal sealed class UnbuiltOwnerMissionService<TRequest, TResponse>(ICallerContextAccessor callers) : IService<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : notnull
{
    public ValueTask<Result<TResponse>> Handle(TRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<TResponse>>(callers.Current is { Class: CallerClass.Human, IsMate: false }
            ? SindriErrors.MissionsNotBuilt.With("Missions are not built yet; nothing was changed")
            : SindriErrors.MissionOwnersOnly.With("Approving, resuming and cancelling are the owner's. Do it in the app."));
}

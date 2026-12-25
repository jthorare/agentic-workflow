using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>
/// The stub of a write that is the owner's, at the computer or on a paired device: it refuses every agent session with SND-MISSION-013, and the owner with SND-MISSION-020. The check stands in the service because the
/// authorization table gives agent sessions the owner's commands; W26 keeps it.
/// </summary>
internal sealed class UnbuiltOwnerMissionService<TRequest, TResponse>(ICallerContextAccessor callers) : IService<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : notnull
{
    public ValueTask<Result<TResponse>> Handle(TRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<TResponse>>(callers.Current is { Class: CallerClass.Human, IsMate: false } or { Class: CallerClass.RemoteHuman, RemoteDevice: not null }
            ? SindriErrors.MissionsNotBuilt.With("Missions are not built yet; nothing was changed")
            : SindriErrors.MissionOwnersOnly.With(SindriErrors.MissionOwnersOnly.Title));
}

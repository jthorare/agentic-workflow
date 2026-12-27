using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.Missions;

/// <summary>The contract's stub: refuses with SND-MISSION-020 until W26 puts a service of its own behind each request.</summary>
internal sealed class UnbuiltMissionService<TRequest, TResponse> : IService<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : notnull
{
    public ValueTask<Result<TResponse>> Handle(TRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<TResponse>>(SindriErrors.MissionsNotBuilt.With("Missions are not built yet; nothing was read or changed"));
}

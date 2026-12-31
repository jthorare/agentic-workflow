using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.ReviveSession;

namespace Aw.Sindri.Host.Endpoints;

internal static class ReviveSessionEndpoint
{
    internal static RouteGroupBuilder MapReviveSession(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/launches/{launchId}/revive", static async (string launchId, IService<ReviveSessionRequest, CommandAccepted> service, CancellationToken ct) =>
            LaunchId.TryParse(launchId, provider: null, out var launch)
                ? (await service.Handle(new ReviveSessionRequest(launch), ct).ConfigureAwait(false)).ToHttpResult()
                : ((Result<CommandAccepted>)SindriErrors.InvalidInput.With("the launch id is 'LCH-' and 32 hex digits")).ToHttpResult())
            .WithContract<Contracts.CommandAcceptedView>();
        return group;
    }
}

using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.ReviveSession;

internal sealed class ReviveSessionService(LaunchRevival revival, ICallerContextAccessor callers) : IService<ReviveSessionRequest, CommandAccepted>
{
    public async ValueTask<Result<CommandAccepted>> Handle(ReviveSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { Class: CallerClass.Human or CallerClass.RemoteHuman } caller)
        {
            return SindriErrors.AuthRefused.With("only a person brings a lost agent back");
        }

        var revived = await revival.Revive(request.Launch, cancellationToken).ConfigureAwait(false);
        return revived.IsError ? revived.Error : new CommandAccepted(caller.CommandId, revived.Value);
    }
}
